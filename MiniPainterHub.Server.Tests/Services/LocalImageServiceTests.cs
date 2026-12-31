using FluentAssertions;
using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Features.Posts;
using MiniPainterHub.Server.Services.Images;
using MiniPainterHub.Server.Tests.Infrastructure;
using System.Threading;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Options;
using MiniPainterHub.Server.Services;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace MiniPainterHub.Server.Tests.Services;

public class LocalImageServiceTests
{
    [Theory]
    [InlineData("../escape.jpg")]
    [InlineData("nested/../escape.jpg")]
    [InlineData("C:/outside.jpg")]
    public async Task UploadAsync_WhenStorageKeyEscapesRoot_ThrowsDomainValidationException(string fileName)
    {
        var root = CreateTempDirectory();
        try
        {
            var service = CreateService(root);
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("image"));

            var act = async () => await service.UploadAsync(stream, fileName);

            await act.Should().ThrowAsync<DomainValidationException>()
                .WithMessage("Invalid image storage key.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_WhenStorageKeyEscapesRoot_ThrowsDomainValidationException()
    {
        var root = CreateTempDirectory();
        try
        {
            var service = CreateService(root);

            var act = async () => await service.DownloadAsync("../escape.jpg");

            await act.Should().ThrowAsync<DomainValidationException>()
                .WithMessage("Invalid image storage key.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task UploadAsync_WhenStorageKeyIsNestedButSafe_WritesUnderRoot()
    {
        var root = CreateTempDirectory();
        try
        {
            var service = CreateService(root);
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("image"));

            var url = await service.UploadAsync(stream, "safe/nested.jpg");

            url.Should().Be("/uploads/images/safe%2Fnested.jpg");
            File.Exists(Path.Combine(root, "safe", "nested.jpg")).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Backfill_CreatesRealVariantsAlongsideALegacyCopyOnlyOnce()
    {
        var root = CreateTempDirectory();
        try
        {
            await using var db = AppDbContextFactory.Create();
            var user = TestData.CreateUser("legacy");
            var post = TestData.CreatePost(1, user.Id);
            var image = new PostImage { ImageUrl = "/uploads/images/folder/photo.jpg" };
            post.Images.Add(image);
            db.Users.Add(user);
            db.Posts.Add(post);
            await db.SaveChangesAsync();

            using var original = new MagickImage(MagickColors.Blue, 1440, 960);
            var bytes = original.ToByteArray(MagickFormat.Jpeg);
            var storage = CreateService(root);
            using var copy = new MemoryStream(bytes);
            await storage.UploadAsync(copy, "folder/photo.jpg");
            var processor = new ImageProcessor(Microsoft.Extensions.Options.Options.Create(new ImagesOptions()),
                NullLogger<ImageProcessor>.Instance);
            var job = new PostImageBackfill(db, storage, processor);
            (await job.RunAsync(CancellationToken.None)).Should().Be(1);
            db.ChangeTracker.Clear();
            (await job.RunAsync(CancellationToken.None)).Should().Be(0);

            var folder = Path.Combine(root, "folder");
            File.ReadAllBytes(Path.Combine(folder, "photo.jpg")).Should().Equal(bytes);
            image.ImageUrl.Should().Be("/uploads/images/folder/photo.jpg");
            foreach (var (url, width) in new[] { (image.PreviewUrl!, 960), (image.ThumbnailUrl!, 320) })
            {
                url.Should().StartWith("/uploads/images/folder/");
                using var variant = new MagickImage(Path.Combine(folder, Path.GetFileName(url)));
                variant.Width.Should().Be((uint)width);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static LocalImageService CreateService(string root)
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns(root);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageStorage:LocalPath"] = root,
                ["ImageStorage:RequestPath"] = "/uploads/images"
            })
            .Build();

        return new LocalImageService(env.Object, configuration, Microsoft.Extensions.Options.Options.Create(new ImagesOptions()));
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "MiniPainterHubTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
