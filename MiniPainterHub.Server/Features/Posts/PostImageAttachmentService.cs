using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Features.Media;
using MiniPainterHub.Server.Imaging;
using MiniPainterHub.Server.Options;
using MiniPainterHub.Server.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiniPainterHub.Server.Features.Posts;

public sealed class PostImageAttachmentService : IPostImageAttachmentService
{
    private readonly AppDbContext _appDbContext;
    private readonly IImageService _imageService;
    private readonly IImageProcessor _imageProcessor;
    private readonly IImageStore _imageStore;
    private readonly IUploadConcurrencyLimiter _uploadConcurrencyLimiter;
    private readonly ImagesOptions _imageOptions;
    private readonly ILogger<PostImageAttachmentService> _logger;

    public PostImageAttachmentService(
        AppDbContext appDbContext,
        IImageService imageService,
        IImageProcessor imageProcessor,
        IImageStore imageStore,
        IOptions<ImagesOptions> imageOptions,
        ILogger<PostImageAttachmentService> logger)
        : this(
            appDbContext,
            imageService,
            imageProcessor,
            imageStore,
            NoopUploadConcurrencyLimiter.Instance,
            imageOptions,
            logger)
    {
    }

    public PostImageAttachmentService(
        AppDbContext appDbContext,
        IImageService imageService,
        IImageProcessor imageProcessor,
        IImageStore imageStore,
        IUploadConcurrencyLimiter uploadConcurrencyLimiter,
        IOptions<ImagesOptions> imageOptions,
        ILogger<PostImageAttachmentService> logger)
    {
        _appDbContext = appDbContext ?? throw new ArgumentNullException(nameof(appDbContext));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
        _imageStore = imageStore ?? throw new ArgumentNullException(nameof(imageStore));
        _uploadConcurrencyLimiter = uploadConcurrencyLimiter ?? throw new ArgumentNullException(nameof(uploadConcurrencyLimiter));
        _imageOptions = imageOptions?.Value ?? throw new ArgumentNullException(nameof(imageOptions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void ValidateCreateWithImages(CreateImagePostDto dto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dto);
        cancellationToken.ThrowIfCancellationRequested();

        if (dto.Images is null || dto.Images.Count == 0 || dto.Images.Any(image => image.Length == 0))
        {
            throw new DomainValidationException("Invalid post images.", new Dictionary<string, string[]>
            {
                ["Images"] = new[] { "Select at least one photo and remove any empty files." }
            });
        }

        if (dto.Images.Count > PostImageUploadValidator.MaxImagesPerPost)
        {
            throw new DomainValidationException("Invalid post images.", new Dictionary<string, string[]>
            {
                ["Images"] = new[] { $"A maximum of {PostImageUploadValidator.MaxImagesPerPost} images is allowed." }
            });
        }

        PostImageUploadValidator.Validate(dto.Images, dto.Thumbnails, _imageOptions);
    }

    public async Task<List<PostImage>> StoreImagesAsync(CreateImagePostDto dto, CancellationToken ct)
    {
        var files = dto.Images ?? throw new ArgumentNullException(nameof(dto.Images));
        var batchId = Guid.NewGuid();
        var staged = new List<PostImage>();
        try
        {
            await using var permit = await _uploadConcurrencyLimiter.TryAcquireAsync(ct)
                ?? throw new UploadConcurrencyLimitExceededException();

            for (var i = 0; i < files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var file = files[i];
                var contentType = PostImageUploadValidator.ResolveContentType(file);
                await using var stream = file.OpenReadStream();
                var image = new PostImage();
                staged.Add(image);
                if (_imageOptions.Enabled)
                {
                    var variants = await _imageProcessor.ProcessAsync(stream, contentType, ct);
                    var imageId = Guid.NewGuid();
                    // Record the target before writing so partial variant uploads can be removed.
                    image.StoredImageId = imageId;
                    image.ImageStorageKey = batchId.ToString("D");
                    var stored = await _imageStore.SaveAsync(batchId, imageId, variants, ct);
                    image.ImageUrl = stored.MaxUrl;
                    image.PreviewUrl = stored.PreviewUrl;
                    image.ThumbnailUrl = stored.ThumbUrl;
                    image.Width = variants.Max.Width;
                    image.Height = variants.Max.Height;
                }
                else
                {
                    image.ImageStorageKey = PostImageStorageKeys.CreateImageKey(batchId, i, contentType);
                    image.ImageUrl = await _imageService.UploadAsync(stream, image.ImageStorageKey);
                    image.PreviewUrl = image.ImageUrl;
                    ct.ThrowIfCancellationRequested();
                    if (dto.Thumbnails is not null && i < dto.Thumbnails.Count && dto.Thumbnails[i] is { Length: > 0 } thumb)
                    {
                        await using var thumbStream = thumb.OpenReadStream();
                        image.ThumbnailStorageKey = PostImageStorageKeys.CreateThumbnailKey(
                            batchId, i, PostImageUploadValidator.ResolveContentType(thumb));
                        image.ThumbnailUrl = await _imageService.UploadAsync(thumbStream, image.ThumbnailStorageKey);
                    }
                }

                if (string.IsNullOrWhiteSpace(image.ImageUrl) || string.IsNullOrWhiteSpace(image.PreviewUrl)
                    || ((_imageOptions.Enabled || image.ThumbnailStorageKey != null) && string.IsNullOrWhiteSpace(image.ThumbnailUrl)))
                {
                    throw new InvalidOperationException("Image storage returned incomplete URLs.");
                }
            }

            ct.ThrowIfCancellationRequested();
            return staged;
        }
        catch
        {
            _logger.LogWarning("Post image upload failed for batch {BatchId}. Cleaning up staged files.", batchId);
            await CleanupDeletedPostImagesAsync(0, staged);
            throw;
        }
    }

    public async Task<List<PostImageDto>> AddImagesAsync(int postId, IEnumerable<PostImageDto> images)
    {
        var post = await _appDbContext.Posts
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted)
            ?? throw new NotFoundException("Post not found.");

        var incoming = images ?? Enumerable.Empty<PostImageDto>();
        var remainingSlots = Math.Max(0, PostImageUploadValidator.MaxImagesPerPost - post.Images.Count);
        var toAdd = incoming
            .Take(remainingSlots)
            .Select(pending => new PostImage
            {
                PostId = postId,
                ImageUrl = pending.ImageUrl,
                PreviewUrl = string.IsNullOrWhiteSpace(pending.PreviewUrl) ? pending.ImageUrl : pending.PreviewUrl,
                ThumbnailUrl = pending.ThumbnailUrl,
                Width = pending.Width,
                Height = pending.Height
            })
            .ToList();

        foreach (var entity in toAdd)
        {
            post.Images.Add(entity);
        }

        post.UpdatedUtc = DateTime.UtcNow;
        await _appDbContext.SaveChangesAsync();

        return await _appDbContext.PostImages
            .Where(i => i.PostId == postId)
            .OrderBy(i => i.Id)
            .Select(i => new PostImageDto
            {
                Id = i.Id,
                ImageUrl = i.ImageUrl,
                PreviewUrl = i.PreviewUrl,
                ThumbnailUrl = i.ThumbnailUrl,
                Width = i.Width,
                Height = i.Height
            })
            .ToListAsync();
    }

    public async Task CleanupUnpublishedAsync(IReadOnlyList<PostImage> images)
    {
        // A connection or response can fail after the database committed the whole batch.
        // If the outcome cannot be confirmed, preserve the files for reconciliation.
        var key = images[0].ImageStorageKey;
        try
        {
            if (await _appDbContext.PostImages.AsNoTracking().AnyAsync(i => i.ImageStorageKey == key))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unknown post commit outcome. Retaining upload {Key}.", key);
            return;
        }

        await CleanupDeletedPostImagesAsync(0, images);
    }

    public async Task CleanupDeletedPostImagesAsync(int postId, IEnumerable<PostImage> images)
    {
        foreach (var image in images)
        {
            var key = image.ImageStorageKey;
            if (image.StoredImageId is Guid imageId)
            {
                // Older variant folders used the numeric post ID. Legacy raw files use literal keys.
                var folder = new Guid(postId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                if (Guid.TryParseExact(key, "D", out var batchId))
                {
                    folder = batchId;
                    key = null;
                }

                try
                {
                    await _imageStore.DeleteAsync(folder, imageId, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to clean up post image {Folder}/{ImageId}", folder, imageId);
                }
            }

            foreach (var file in new[] { key, image.ThumbnailStorageKey, PostImageBackfill.PreviewKey(image) }.Distinct(StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(file))
                {
                    continue;
                }

                try
                {
                    await _imageService.DeleteAsync(file);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to clean up post image file {File}", file);
                }
            }
        }
    }

    private sealed class NoopUploadConcurrencyLimiter : IUploadConcurrencyLimiter
    {
        public static readonly NoopUploadConcurrencyLimiter Instance = new();

        public ValueTask<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<IAsyncDisposable?>(NoopPermit.Instance);
    }

    private sealed class NoopPermit : IAsyncDisposable
    {
        public static readonly NoopPermit Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
