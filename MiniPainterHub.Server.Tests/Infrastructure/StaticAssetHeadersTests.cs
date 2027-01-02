using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace MiniPainterHub.Server.Tests.Infrastructure;

public class StaticAssetHeadersTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/_framework/dotnet.js")]
    [InlineData("/_framework/blazor.webassembly.js")]
    [InlineData("/css/app.css")]
    [InlineData("/JSHelpers/domHelpers.js")]
    [InlineData("/service-worker.js")]
    [InlineData("/service-worker-assets.js")]
    [InlineData("/MiniPainterHub.WebApp.styles.css")]
    public async Task UnversionedAssets_RequirePrivateRevalidation(string path)
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl.Should().Be(CacheControlHeaderValue.Parse("private, no-cache"));
    }

    [Fact]
    public async Task BootResources_AreAvailableAndCachedByTheirPublishedNames()
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();
        var loader = await client.GetStringAsync("/_framework/dotnet.js");
        const string startMarker = "/*json-start*/";
        var start = loader.IndexOf(startMarker, StringComparison.Ordinal);
        var end = loader.IndexOf("/*json-end*/", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0);
        end.Should().BeGreaterThan(start);

        using var manifest = JsonDocument.Parse(loader[(start + startMarker.Length)..end]);
        var names = manifest.RootElement.GetProperty("resources").EnumerateObject()
            .Where(group => group.Value.ValueKind == JsonValueKind.Array)
            .SelectMany(group => group.Value.EnumerateArray())
            .Select(resource => resource.GetProperty("name").GetString()!)
            .Select(name => name[(name.LastIndexOf('/') + 1)..])
            .Distinct()
            .ToArray();
        names.Should().Contain(name => name.StartsWith("MiniPainterHub.WebApp.", StringComparison.Ordinal));

        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("br, gzip");
        foreach (var name in names)
        {
            // Debug also references the multi-extension Hot Reload module via two relative URLs.
            var expected = name.EndsWith(".lib.module.js", StringComparison.Ordinal)
                ? "private, no-cache"
                : "public, max-age=31536000, immutable";
            using var response = await client.GetAsync($"/_framework/{name}", HttpCompletionOption.ResponseHeadersRead);
            response.StatusCode.Should().Be(HttpStatusCode.OK, "the loader lists {0}", name);
            response.Headers.CacheControl.Should().Be(CacheControlHeaderValue.Parse(expected), "for {0}", name);
        }
    }

    [Theory]
    [InlineData("/_framework/Missing.abcdefghij.wasm")]
    [InlineData("/css/missing.css")]
    public async Task MissingAssets_AreNeverStored(string path)
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.CacheControl.Should().Be(CacheControlHeaderValue.Parse("no-store"));
    }

    [Fact]
    public async Task NotModified_KeepsTheOriginalCachePolicy()
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();
        const string path = "/_framework/dotnet.js";
        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull();
        client.DefaultRequestHeaders.IfNoneMatch.Add(response.Headers.ETag!);
        using var revalidated = await client.GetAsync(path);

        revalidated.StatusCode.Should().Be(HttpStatusCode.NotModified);
        revalidated.Headers.CacheControl.Should().Be(CacheControlHeaderValue.Parse("private, no-cache"));
    }
}
