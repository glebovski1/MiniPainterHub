using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Features.Media;
using MiniPainterHub.Server.Identity;
using MiniPainterHub.Server.Options;
using MiniPainterHub.Server.Tests.Infrastructure;
using MiniPainterHub.Server.Services.Interfaces;
using MiniPainterHub.Server.Services.Models;
using ImageMagick;
using Xunit;

namespace MiniPainterHub.Server.Tests.Controllers;

public class PostsUploadTests : IClassFixture<PostsUploadTests.TestApplicationFactory>
{
    private readonly TestApplicationFactory _factory;

    public PostsUploadTests(TestApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UploadEndpoint_PersistsThreeVariantsAndReturnsMaxUrl()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");

        using var imageStream = await CreateImageAsync(1600, 900);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Title"), "Title");
        form.Add(new StringContent("Body"), "Content");

        var imageContent = new StreamContent(imageStream);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(imageContent, "images", "photo.jpg");

        var response = await client.PostAsync("/api/Posts/with-image", form);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var dto = await response.Content.ReadFromJsonAsync<PostDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        dto.Should().NotBeNull();
        dto!.ImageUrl.Should().NotBeNull();
        dto.ImageUrl.Should().Contain("_max.");
        dto.Images.Should().NotBeNull();
        dto.Images.Should().HaveCountGreaterOrEqualTo(1);
        dto.Images![0].PreviewUrl.Should().NotBeNull();
        dto.Images[0].PreviewUrl.Should().Contain("_preview.");

        var store = _factory.Services.GetRequiredService<TestImageStore>();
        store.Saved.Count.Should().Be(3);
        var names = store.Saved.Select(s => s.Name).ToList();
        names.Should().Contain(name => name.Contains("_max.", StringComparison.OrdinalIgnoreCase));
        names.Should().Contain(name => name.Contains("_preview.", StringComparison.OrdinalIgnoreCase));
        names.Should().Contain(name => name.Contains("_thumb.", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UploadEndpoint_WhenTagsProvided_PersistsAndReturnsTags()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");

        using var imageStream = await CreateImageAsync(1200, 800);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Tagged title"), "Title");
        form.Add(new StringContent("Tagged body"), "Content");
        form.Add(new StringContent("glazing"), "tags");
        form.Add(new StringContent("nmm"), "tags");

        var imageContent = new StreamContent(imageStream);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(imageContent, "images", "photo.jpg");

        var response = await client.PostAsync("/api/Posts/with-image", form);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var dto = await response.Content.ReadFromJsonAsync<PostDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        dto.Should().NotBeNull();
        dto!.Tags.Select(tag => tag.Name).Should().Equal("glazing", "nmm");

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = await context.Posts
            .Include(p => p.PostTags)
            .ThenInclude(pt => pt.Tag)
            .SingleAsync();

        post.PostTags.Select(pt => pt.Tag.DisplayName).Should().Equal("glazing", "nmm");
    }

    [Fact]
    public async Task UploadEndpoint_RejectsUnsupportedMimeType()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");

        var bytes = new byte[1024];
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Title"), "Title");
        form.Add(new StringContent("Body"), "Content");

        var imageContent = new ByteArrayContent(bytes);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/heic");
        form.Add(imageContent, "images", "test.heic");

        var response = await client.PostAsync("/api/Posts/with-image", form);
        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);

        var store = _factory.Services.GetRequiredService<TestImageStore>();
        store.Saved.Should().BeEmpty();
        await AssertNoPersistedPostDataAsync();
    }

    [Fact]
    public async Task UploadEndpoint_RejectsOversizedUploads()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");

        var bytes = new byte[20 * 1024 * 1024 + 1];
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Title"), "Title");
        form.Add(new StringContent("Body"), "Content");

        var imageContent = new ByteArrayContent(bytes);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(imageContent, "images", "large.jpg");

        var response = await client.PostAsync("/api/Posts/with-image", form);
        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);

        var store = _factory.Services.GetRequiredService<TestImageStore>();
        store.Saved.Should().BeEmpty();
        await AssertNoPersistedPostDataAsync();
    }

    [Fact]
    public async Task UploadEndpoint_WhenPipelineEnabled_RejectsClientSuppliedThumbnails()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Title"), "Title");
        form.Add(new StringContent("Body"), "Content");

        var imageContent = new ByteArrayContent(new byte[1024]);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(imageContent, "images", "photo.jpg");

        var thumbContent = new ByteArrayContent(new byte[512]);
        thumbContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(thumbContent, "thumbnails", "thumb.jpg");

        var response = await client.PostAsync("/api/Posts/with-image", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var payload = await response.Content.ReadAsStringAsync();
        payload.Should().Contain("client-supplied thumbnails are not accepted");
        await AssertNoPersistedPostDataAsync();
    }

    [Fact]
    public void PostImageUploadValidator_WhenAggregateBodyExceedsLimit_ThrowsImageTooLargeException()
    {
        var images = Enumerable.Range(0, PostImageUploadRules.MaxImagesPerPost)
            .Select(i => CreateFormFileWithDeclaredLength(
                PostImageUploadRules.MaxUploadBytes,
                $"photo-{i}.jpg",
                "image/jpeg"))
            .ToList();
        var thumbnails = new List<IFormFile>
        {
            CreateFormFileWithDeclaredLength(
                PostImageUploadRules.MultipartFormOverheadBytes + 1,
                "thumb.jpg",
                "image/jpeg")
        };

        var act = () => PostImageUploadValidator.Validate(
            images,
            thumbnails,
            new ImagesOptions { Enabled = false });

        act.Should().Throw<ImageTooLargeException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PhotoEndpoint_RejectsMissingImagesWithoutCreatingTextPost(bool sendEmptyFile)
    {
        await _factory.ResetAsync();
        await SeedUserAsync();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Test");
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Title"), "Title" },
            { new StringContent("Body"), "Content" }
        };
        if (sendEmptyFile)
        {
            var empty = new ByteArrayContent(Array.Empty<byte>());
            empty.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(empty, "images", "empty.jpg");
        }
        using var response = await client.PostAsync("/api/posts/with-image", form);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertNoPersistedPostDataAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ArchiveBeforeOrDuringUpload_PreventsPublication(bool archiveDuringUpload)
    {
        await _factory.ResetAsync();
        await SeedUserAsync();
        using var owner = _factory.Services.CreateScope();
        var projects = owner.ServiceProvider.GetRequiredService<IHobbyProjectService>();
        var project = await projects.CreateAsync(TestAuthHandler.TestUserId, new CreateHobbyProjectDto
        {
            Title = "Squad",
            Description = "Work in progress",
            Kind = HobbyProjectKinds.Miniature
        });
        using var upload = _factory.Services.CreateScope();
        var store = upload.ServiceProvider.GetRequiredService<TestImageStore>();
        if (archiveDuringUpload)
        {
            store.AfterSave = () => projects.ArchiveAsync(TestAuthHandler.TestUserId, project.Id);
        }
        else
        {
            await projects.ArchiveAsync(TestAuthHandler.TestUserId, project.Id);
        }

        using var file = await CreateImageAsync(200, 200);
        var dto = new CreateImagePostDto
        {
            Title = "Paint",
            Content = "Body",
            ProjectId = project.Id,
            Images = [CreateFormFile(file, "one.jpg", "image/jpeg")]
        };
        var service = upload.ServiceProvider.GetRequiredService<IPostService>();
        await Assert.ThrowsAsync<ConflictException>(() => service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default));
        store.DeletedImages.Should().HaveCount(archiveDuringUpload ? 1 : 0);
        store.Saved.Should().BeEmpty();
        await AssertNoPersistedPostDataAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SecondUploadFailure_AttemptsEveryCleanupEvenIfDeletionFails(bool failCleanup)
    {
        await _factory.ResetAsync();
        await SeedUserAsync();
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<TestImageStore>();
        store.ThrowOnDelete = failCleanup;
        store.AfterSave = () => store.Saved.Count == 6
            ? throw new IOException("Second photo failed")
            : Task.CompletedTask;
        using var first = await CreateImageAsync(100, 100);
        using var second = await CreateImageAsync(100, 200);
        var dto = new CreateImagePostDto
        {
            Title = "Paint",
            Content = "Body",
            Images = [CreateFormFile(first, "one.jpg", "image/jpeg"), CreateFormFile(second, "two.jpg", "image/jpeg")]
        };
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();
        var failure = await Assert.ThrowsAsync<IOException>(() => service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default));
        failure.Message.Should().Be("Second photo failed");
        store.DeletedImages.Should().HaveCount(2);
        store.Saved.Should().HaveCount(failCleanup ? 6 : 0);
        await AssertNoPersistedPostDataAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommitFailure_DeletesFilesOnlyIfPublicationDidNotCommit(bool committed)
    {
        await _factory.ResetAsync();
        await SeedUserAsync();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();
        var store = scope.ServiceProvider.GetRequiredService<TestImageStore>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (committed)
        {
            db.SavedChanges += (_, _) => throw new IOException("Lost commit response");
        }
        else
        {
            db.SavingChanges += (_, _) => throw new IOException("Commit refused");
        }

        using var file = await CreateImageAsync(200, 200);
        var dto = new CreateImagePostDto
        {
            Title = "Paint",
            Content = "Body",
            Images = [CreateFormFile(file, "one.jpg", "image/jpeg")]
        };
        await Assert.ThrowsAsync<IOException>(() => service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default));
        if (committed)
        {
            store.Saved.Should().HaveCount(3);
            store.DeletedImages.Should().BeEmpty();
            using var read = _factory.Services.CreateScope();
            var published = await read.ServiceProvider.GetRequiredService<AppDbContext>().Posts.Include(p => p.Images).SingleAsync();
            published.Images.Should().ContainSingle();
        }
        else
        {
            store.Saved.Should().BeEmpty();
            await AssertNoPersistedPostDataAsync();
        }
    }

    [Fact]
    public async Task PhotoPost_IsInvisibleUntilComplete_CancellationThenRetryPublishesOnce()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();
        var store = scope.ServiceProvider.GetRequiredService<TestImageStore>();
        using var first = await CreateImageAsync(200, 200);
        using var second = await CreateImageAsync(300, 200);
        var dto = new CreateImagePostDto
        {
            Title = "Paint",
            Content = "Body",
            Tags = ["glaze"],
            Images = [CreateFormFile(first, "one.jpg", "image/jpeg"), CreateFormFile(second, "two.jpg", "image/jpeg")]
        };
        using var cancellation = new System.Threading.CancellationTokenSource();
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.AfterSave = async () =>
        {
            paused.TrySetResult();
            await resume.Task;
        };
        var publishing = service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, cancellation.Token);
        try
        {
            await paused.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await AssertNoPersistedPostDataAsync();
        }
        finally
        {
            cancellation.Cancel();
            resume.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => publishing);
        await AssertNoPersistedPostDataAsync();
        store.Saved.Should().BeEmpty();
        store.AfterSave = null;
        using var retry = _factory.Services.CreateScope();
        var created = await retry.ServiceProvider.GetRequiredService<IPostService>()
            .CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default);
        var db = retry.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Posts.SingleAsync()).Id.Should().Be(created.Id);
        (await db.PostImages.CountAsync()).Should().Be(2);
        (await db.PostTags.CountAsync()).Should().Be(1);
        created.Images!.Select(image => image.ImageUrl).Should().Equal(
            store.Saved.Where(v => v.Name.Contains("_max.")).Select(v => $"https://test.local/images/{v.PostId:D}/{v.ImageId:D}_max.{v.Variant.Extension}"));
    }

    [Fact]
    public async Task ServiceCreateWithImagesAsync_PersistsVariants()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();
        var store = scope.ServiceProvider.GetRequiredService<TestImageStore>();

        using var imageStream = await CreateImageAsync(1600, 900);
        var formFile = CreateFormFile(imageStream, "photo.jpg", "image/jpeg");

        var dto = new CreateImagePostDto
        {
            Title = "Title",
            Content = "Body",
            Images = new List<IFormFile> { formFile }
        };

        var result = await service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default);

        result.ImageUrl.Should().NotBeNullOrEmpty();
        result.Images.Should().NotBeNull();
        result.Images![0].PreviewUrl.Should().NotBeNullOrEmpty();
        store.Saved.Should().HaveCount(3);
    }

    [Fact]
    public async Task ServiceCreateWithImagesAsync_UnsupportedMimeType_Throws()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();

        using var imageStream = await CreateImageAsync(200, 200);
        var formFile = CreateFormFile(imageStream, "photo.heic", "image/heic");

        var dto = new CreateImagePostDto
        {
            Title = "Title",
            Content = "Body",
            Images = new List<IFormFile> { formFile }
        };

        var act = async () => await service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default);

        await act.Should().ThrowAsync<UnsupportedImageContentTypeException>();
        await AssertNoPersistedPostDataAsync();
    }

    [Fact]
    public async Task ServiceCreateWithImagesAsync_WhenStoreSaveFails_RemovesPostAndStoredVariants()
    {
        await _factory.ResetAsync();
        await SeedUserAsync();

        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPostService>();
        var store = scope.ServiceProvider.GetRequiredService<TestImageStore>();
        store.ThrowAfterSave = true;

        using var imageStream = await CreateImageAsync(1600, 900);
        var formFile = CreateFormFile(imageStream, "photo.jpg", "image/jpeg");

        var dto = new CreateImagePostDto
        {
            Title = "Title",
            Content = "Body",
            Images = new List<IFormFile> { formFile }
        };

        var act = async () => await service.CreateWithImagesAsync(TestAuthHandler.TestUserId, dto, default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Simulated image store failure.");

        store.Saved.Should().BeEmpty();
        store.DeletedImages.Should().ContainSingle();
        await AssertNoPersistedPostDataAsync();
    }

    private async Task AssertNoPersistedPostDataAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.Posts.CountAsync()).Should().Be(0);
        (await context.PostImages.CountAsync()).Should().Be(0);
        (await context.PostTags.CountAsync()).Should().Be(0);
        (await context.HobbyProjectEntries.CountAsync()).Should().Be(0);
    }

    private async Task SeedUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Users.RemoveRange(context.Users);
        context.Users.Add(new ApplicationUser
        {
            Id = TestAuthHandler.TestUserId,
            UserName = "tester",
            Email = "tester@example.com"
        });
        await context.SaveChangesAsync();
    }

    private static async Task<Stream> CreateImageAsync(int width, int height)
    {
        using var image = new MagickImage(MagickColors.Transparent, (uint)width, (uint)height);
        var ms = new MemoryStream();
        await image.WriteAsync(ms, MagickFormat.Jpeg);
        ms.Position = 0;
        return ms;
    }

    private static IFormFile CreateFormFile(Stream stream, string fileName, string contentType)
    {
        stream.Position = 0;
        return new FormFile(stream, 0, stream.Length, "images", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static IFormFile CreateFormFileWithDeclaredLength(long length, string fileName, string contentType)
    {
        var stream = new MemoryStream(new byte[] { 0 });
        return new FormFile(stream, 0, length, "images", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    public class TestApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = Guid.NewGuid().ToString();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            // This shared fixture submits more than six requests per minute as one test user.
            builder.UseSetting("TrafficShaping:Upload:PermitLimit", "30");
            builder.ConfigureServices(services =>
            {
                services.ReplaceAppDbContextWithInMemory(_databaseName);

                services.RemoveAll(typeof(IImageStore));
                services.AddSingleton<TestImageStore>();
                services.AddSingleton<IImageStore>(sp => sp.GetRequiredService<TestImageStore>());

                services.RemoveAll(typeof(IImageService));
                services.AddSingleton<IImageService, FakeImageService>();

                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

                services.AddAuthorization(options =>
                {
                    options.DefaultPolicy = new AuthorizationPolicyBuilder("Test")
                        .RequireAuthenticatedUser()
                        .Build();
                });
            });
        }

        public async Task ResetAsync()
        {
            using var scope = Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Database.EnsureDeletedAsync();
            await context.Database.EnsureCreatedAsync();
            scope.ServiceProvider.GetRequiredService<TestImageStore>().Clear();
        }
    }

    public class TestImageStore : IImageStore
    {
        private readonly List<StoredVariant> _saved = new();
        private readonly List<(Guid PostId, Guid ImageId)> _deletedImages = new();

        public IReadOnlyList<StoredVariant> Saved => _saved;
        public IReadOnlyList<(Guid PostId, Guid ImageId)> DeletedImages => _deletedImages;
        public bool ThrowAfterSave { get; set; }
        public bool ThrowOnDelete { get; set; }

        public Func<Task>? AfterSave { get; set; }

        public async Task<ImageStoreResult> SaveAsync(Guid postId, Guid imageId, ImageVariants variants, System.Threading.CancellationToken ct)
        {
            lock (_saved)
            {
                SaveVariant(postId, imageId, "max", variants.Max);
                SaveVariant(postId, imageId, "preview", variants.Preview);
                SaveVariant(postId, imageId, "thumb", variants.Thumb);
            }

            if (AfterSave is not null)
            {
                await AfterSave();
            }
            if (ThrowAfterSave)
            {
                throw new InvalidOperationException("Simulated image store failure.");
            }

            var baseUrl = $"https://test.local/images/{postId:D}/";
            var result = new ImageStoreResult(
                baseUrl + $"{imageId:D}_max.{variants.Max.Extension}",
                baseUrl + $"{imageId:D}_preview.{variants.Preview.Extension}",
                baseUrl + $"{imageId:D}_thumb.{variants.Thumb.Extension}");
            return result;
        }

        public Task DeleteAsync(Guid postId, Guid imageId, System.Threading.CancellationToken ct)
        {
            lock (_saved)
            {
                _deletedImages.Add((postId, imageId));
                if (ThrowOnDelete)
                {
                    throw new IOException("Failed cleanup");
                }
                _saved.RemoveAll(variant => variant.PostId == postId && variant.ImageId == imageId);
            }

            return Task.CompletedTask;
        }

        public void Clear()
        {
            lock (_saved)
            {
                _saved.Clear();
                _deletedImages.Clear();
            }

            ThrowAfterSave = false;
            ThrowOnDelete = false;
            AfterSave = null;
        }

        private void SaveVariant(Guid postId, Guid imageId, string suffix, ImageVariant variant)
        {
            _saved.Add(new StoredVariant(postId, imageId, $"{postId:D}_{imageId:D}_{suffix}.{variant.Extension}", variant));
        }

        public record StoredVariant(Guid PostId, Guid ImageId, string Name, ImageVariant Variant);
    }

    public class FakeImageService : IImageService
    {
        public Task DeleteAsync(string fileName) => Task.CompletedTask;

        public Task<Stream> DownloadAsync(string fileName) => Task.FromResult<Stream>(new MemoryStream());

        public Task<string> UploadAsync(Stream fileStream, string fileName) => Task.FromResult($"https://test.local/{fileName}");
    }

    public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string TestUserId = "test-user";

        public TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, TestUserId),
                new Claim(ClaimTypes.Name, "test@example.com")
            };

            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
