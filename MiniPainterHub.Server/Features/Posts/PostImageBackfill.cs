using Microsoft.EntityFrameworkCore;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Services.Interfaces;
using MiniPainterHub.Server.Services.Models;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiniPainterHub.Server.Features.Posts;

/// <summary>Creates missing feed variants for legacy uploads, leaving the original keys and URLs intact.</summary>
internal sealed class PostImageBackfill(AppDbContext db, IImageService storage, IImageProcessor processor)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var images = await db.PostImages.Where(i => !i.Post.IsDeleted && i.StoredImageId == null
            && (i.PreviewUrl == null || i.PreviewUrl == "" || i.PreviewUrl == i.ImageUrl || i.ThumbnailUrl == null || i.ThumbnailUrl == ""
                || i.ThumbnailUrl == i.ImageUrl || i.Width == null || i.Height == null))
            .OrderBy(i => i.Id).ToListAsync(cancellationToken);

        foreach (var image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = OriginalKey(image);
            await using var input = await storage.DownloadAsync(key);
            var variants = await processor.ProcessAsync(input, null, cancellationToken);
            if (string.IsNullOrWhiteSpace(image.PreviewUrl) || image.PreviewUrl == image.ImageUrl)
            {
                image.PreviewUrl = await UploadAsync(variants.Preview, VariantKey(key, image.Id, "preview", variants.Preview.Extension));
            }

            if (string.IsNullOrWhiteSpace(image.ThumbnailUrl) || image.ThumbnailUrl == image.ImageUrl)
            {
                image.ThumbnailStorageKey = VariantKey(key, image.Id, "thumb", variants.Thumb.Extension);
                image.ThumbnailUrl = await UploadAsync(variants.Thumb, image.ThumbnailStorageKey);
            }

            image.Width ??= variants.Max.Width;
            image.Height ??= variants.Max.Height;
            await db.SaveChangesAsync(cancellationToken);
        }

        return images.Count;
    }

    // Preview keys are deterministic so a retry after a partial write replaces only the generated copy.
    internal static string? PreviewKey(PostImage image)
    {
        if (image.StoredImageId != null || string.IsNullOrEmpty(image.PreviewUrl))
        {
            return null;
        }

        var path = Uri.UnescapeDataString(image.PreviewUrl.Split('?', '#')[0]);
        var extension = Path.GetExtension(path).TrimStart('.');
        if (extension.Length == 0 || !path.EndsWith($".rp-{image.Id}-preview.{extension}", StringComparison.Ordinal))
        {
            return null;
        }

        var key = VariantKey(OriginalKey(image), image.Id, "preview", extension);
        return path.EndsWith("/" + key, StringComparison.Ordinal) || path == key ? key : null;
    }

    private static string OriginalKey(PostImage image)
    {
        if (!string.IsNullOrWhiteSpace(image.ImageStorageKey))
        {
            return image.ImageStorageKey;
        }

        const string prefix = "/uploads/images/";
        var url = image.ImageUrl.Split('?', '#')[0];
        var path = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
        var key = Uri.UnescapeDataString(path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? path[prefix.Length..] : Path.GetFileName(path));
        if (string.IsNullOrWhiteSpace(key) || key.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(key))
        {
            throw new InvalidOperationException($"Unknown storage key for post image {image.Id}.");
        }

        return key;
    }

    private static string VariantKey(string original, int id, string kind, string extension) =>
        $"{original}.rp-{id}-{kind}.{extension}";

    private async Task<string> UploadAsync(ImageVariant variant, string key)
    {
        using var stream = new MemoryStream(variant.Content, writable: false);
        var url = await storage.UploadAsync(stream, key);
        // Legacy local uploads escape the whole key, including folder separators.
        return url.StartsWith("/", StringComparison.Ordinal)
            ? url.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase)
            : url;
    }
}
