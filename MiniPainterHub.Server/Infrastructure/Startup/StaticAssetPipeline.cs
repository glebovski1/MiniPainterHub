using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MiniPainterHub;

public partial class Program
{
    [GeneratedRegex(@"\.[a-z0-9]{10}\.[a-z0-9]+$")]
    private static partial Regex FrameworkFingerprint();

    private static void UseStaticAssetHeaderPolicy(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            // Blazor may rewrite the path to a compressed file before the response starts.
            var path = context.Request.Path.Value ?? string.Empty;
            context.Response.OnStarting(() =>
            {
                ApplySecurityHeaders(context);
                ApplyApiResponseHeaders(context);
                ApplyStaticAssetHeaders(context.Response, path);
                return Task.CompletedTask;
            });

            if (app.Environment.IsProduction() && IsPortableDebugSymbol(context.Request.Path))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next();
        });
    }

    private static void ApplyStaticAssetHeaders(HttpResponse response, string path)
    {
        if (!IsManagedStaticAssetPath(path))
        {
            return;
        }

        response.Headers.CacheControl = response.StatusCode >= StatusCodes.Status400BadRequest
            ? "no-store"
            : ResolveStaticAssetCacheControl(path);
    }

    private static void ApplySecurityHeaders(HttpContext context)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private static void ApplyApiResponseHeaders(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["Pragma"] = "no-cache";
    }

    private static string ResolveStaticAssetCacheControl(string path)
    {
        var fileName = GetRequestFileName(path);
        if (path.StartsWith("/_framework/", StringComparison.OrdinalIgnoreCase))
        {
            return FrameworkFingerprint().IsMatch(fileName)
                ? $"public, max-age={StaticAssetOneYearSeconds}, immutable"
                : "private, no-cache";
        }

        if (IsAlwaysRevalidatedAsset(path, fileName))
        {
            return "private, no-cache";
        }

        if (HasFingerprintInFileName(fileName))
        {
            return $"public, max-age={StaticAssetOneYearSeconds}, immutable";
        }

        if (IsImageAsset(path))
        {
            return $"public, max-age={StaticAssetOneWeekSeconds}";
        }

        return $"public, max-age={StaticAssetOneDaySeconds}";
    }

    private static bool IsManagedStaticAssetPath(string path) =>
        path.StartsWith("/_framework/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/JSHelpers/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/fonts/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/_content/", StringComparison.OrdinalIgnoreCase)
        || IsKnownRootStaticAsset(path);

    private static bool IsKnownRootStaticAsset(string path)
    {
        var fileName = GetRequestFileName(path);
        return string.Equals(path, "/", StringComparison.Ordinal)
            || string.Equals(path, "/index.html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "favicon.png", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "manifest.webmanifest", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "service-worker.js", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "service-worker-assets.js", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "MiniPainterHub.WebApp.styles.css", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAlwaysRevalidatedAsset(string path, string fileName) =>
        string.Equals(path, "/", StringComparison.Ordinal)
        || string.Equals(path, "/index.html", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/JSHelpers/", StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, "service-worker.js", StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, "service-worker-assets.js", StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, "manifest.webmanifest", StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, "MiniPainterHub.WebApp.styles.css", StringComparison.OrdinalIgnoreCase);

    private static bool IsPortableDebugSymbol(PathString path) =>
        path.Value?.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) == true;

    private static string GetRequestFileName(string path)
    {
        var queryStart = path.IndexOf('?', StringComparison.Ordinal);
        var pathOnly = queryStart >= 0 ? path[..queryStart] : path;
        var lastSlash = pathOnly.LastIndexOf('/');
        return lastSlash >= 0 ? pathOnly[(lastSlash + 1)..] : pathOnly;
    }

    private static bool IsImageAsset(string path) =>
        path.EndsWith(".avif", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);

    private static bool HasFingerprintInFileName(string fileName)
    {
        var tokenLength = 0;
        for (var index = 0; index <= fileName.Length; index++)
        {
            var current = index < fileName.Length ? fileName[index] : '.';
            if (IsHexDigit(current))
            {
                tokenLength++;
                continue;
            }

            if (tokenLength >= 8)
            {
                return true;
            }

            tokenLength = 0;
        }

        return false;
    }

    private static bool IsHexDigit(char value) =>
        value is >= '0' and <= '9'
        || value is >= 'a' and <= 'f'
        || value is >= 'A' and <= 'F';
}
