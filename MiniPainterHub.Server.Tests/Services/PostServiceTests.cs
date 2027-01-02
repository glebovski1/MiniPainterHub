using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Options;
using MiniPainterHub.Server.Features.Posts;
using MiniPainterHub.Server.Services;
using MiniPainterHub.Server.Services.Interfaces;
using MiniPainterHub.Server.Services.Models;
using MiniPainterHub.Server.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.Server.Tests.Services;

public class PostServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CreateAsync_WhenUserIdIsMissing_ThrowsUnauthorizedAccessException(string? userId)
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);
        var dto = TestData.CreatePostDto();

        var act = async () => await service.CreateAsync(userId!, dto);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated to create posts.");
    }

    [Fact]
    public async Task CreateAsync_WhenUserDoesNotExist_ThrowsUnauthorizedAccessException()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);
        var dto = TestData.CreatePostDto();

        var act = async () => await service.CreateAsync("missing", dto);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated to create posts.");
    }

    [Theory]
    [InlineData(0, 10, "page", "Page number must be at least 1.")]
    [InlineData(-1, 5, "page", "Page number must be at least 1.")]
    [InlineData(1, 0, "pageSize", "Page size must be between 1 and 100.")]
    [InlineData(2, -3, "pageSize", "Page size must be between 1 and 100.")]
    [InlineData(1, 101, "pageSize", "Page size must be between 1 and 100.")]
    public async Task GetAllAsync_WhenPaginationIsInvalid_ThrowsDomainValidationException(
        int page,
        int pageSize,
        string expectedKey,
        string expectedMessage)
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetAllAsync(page, pageSize);

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Pagination parameters are invalid.");

        exception.Which.Errors.Should().ContainKey(expectedKey)
            .WhoseValue.Should().Contain(expectedMessage);
    }

    [Fact]
    public async Task GetAllAsync_WhenPageAndPageSizeInvalid_ThrowsDomainValidationExceptionWithAllErrors()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetAllAsync(0, 0);

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Pagination parameters are invalid.");

        exception.Which.Errors.Should()
            .ContainKey("page").WhoseValue.Should().Contain("Page number must be at least 1.");
        exception.Which.Errors.Should()
            .ContainKey("pageSize").WhoseValue.Should().Contain("Page size must be between 1 and 100.");
    }

    [Fact]
    public async Task GetAllAsync_WhenPageSizeIsMaximum_IsAccepted()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var result = await service.GetAllAsync(1, 100);

        result.PageSize.Should().Be(100);
    }

    [Fact]
    public async Task CreateAsync_WhenValidUser_PersistsPostAndReturnsDto()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "artist");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var dto = TestData.CreatePostDto(imageCount: 6);
        dto.MiniatureName = "Stormcast Liberator";
        dto.PaintsUsed = "Mephiston Red, Ice Yellow";
        dto.Techniques = "Layering and glazing";
        dto.Difficulty = "Intermediate";
        dto.TimeSpent = "6 hours";
        dto.FeedbackQuestion = "  How are the shadows?  ";
        dto.InspiredBy = "   ";

        var result = await service.CreateAsync(user.Id, dto);

        result.Should().BeEquivalentTo(new
        {
            CreatedById = user.Id,
            Title = dto.Title,
            Content = dto.Content,
            MiniatureName = dto.MiniatureName,
            PaintsUsed = dto.PaintsUsed,
            Techniques = dto.Techniques,
            Difficulty = dto.Difficulty,
            TimeSpent = dto.TimeSpent,
            AuthorName = user.UserName,
            Images = dto.Images!.Take(6).Select(i => new { i.ImageUrl, i.ThumbnailUrl }).ToList()
        }, options => options.ExcludingMissingMembers());
        result.Images.Should().HaveCount(6);
        result.ImageUrl.Should().Be(dto.Images!.First().ImageUrl);

        var storedPost = await context.Posts.Include(p => p.Images).SingleAsync();
        storedPost.CreatedById.Should().Be(user.Id);
        storedPost.MiniatureName.Should().Be(dto.MiniatureName);
        storedPost.PaintsUsed.Should().Be(dto.PaintsUsed);
        storedPost.Techniques.Should().Be(dto.Techniques);
        storedPost.Difficulty.Should().Be(dto.Difficulty);
        storedPost.TimeSpent.Should().Be(dto.TimeSpent);
        storedPost.FeedbackQuestion.Should().Be("How are the shadows?");
        storedPost.InspiredBy.Should().BeNull();
        storedPost.Images.Should().HaveCount(6);
        storedPost.Images.Select(i => i.ImageUrl)
            .Should().BeEquivalentTo(dto.Images!.Take(6).Select(i => i.ImageUrl));
    }

    [Fact]
    public async Task CreateAsync_WhenTagsImagesAndProfileExist_ReturnsSameDtoAsGetById()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "artist");
        user.Profile = TestData.CreateProfile(user.Id, "Display Painter");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var dto = TestData.CreatePostDto(imageCount: 2);
        dto.Tags = new List<string> { "NMM", "Glazing" };
        dto.Images![0].Width = 1600;
        dto.Images[0].Height = 900;
        dto.Images[1].Width = 1200;
        dto.Images[1].Height = 1200;

        var created = await service.CreateAsync(user.Id, dto);
        var loaded = await service.GetByIdAsync(created.Id);

        created.Should().BeEquivalentTo(loaded);
        created.AuthorName.Should().Be("Display Painter");
        created.Tags.Select(tag => tag.Name).Should().Equal("Glazing", "NMM");
        created.Images.Select(image => new { image.ImageUrl, image.PreviewUrl, image.ThumbnailUrl, image.Width, image.Height })
            .Should()
            .Equal(dto.Images.Select(image => new { image.ImageUrl, image.PreviewUrl, image.ThumbnailUrl, image.Width, image.Height }));
    }

    [Fact]
    public async Task UpdateAsync_WhenTagsChange_GetByIdKeepsImageDtoParity()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "artist");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var dto = TestData.CreatePostDto(imageCount: 1);
        dto.Tags = new List<string> { "Before" };
        dto.Images![0].Width = 1024;
        dto.Images[0].Height = 768;
        var created = await service.CreateAsync(user.Id, dto);

        var updated = await service.UpdateAsync(created.Id, user.Id, new UpdatePostDto
        {
            Title = "Updated title",
            Content = "Updated content",
            MiniatureName = "Updated miniature",
            PaintsUsed = "Updated paint list",
            Techniques = "Updated recipe notes",
            Difficulty = "Display",
            TimeSpent = "12 hours",
            FeedbackQuestion = "  Where should I glaze? ",
            InspiredBy = "  A local class ",
            Tags = new List<string> { "Weathering", "Glazing" }
        });
        var loaded = await service.GetByIdAsync(created.Id);

        updated.Should().BeTrue();
        loaded.Title.Should().Be("Updated title");
        loaded.Content.Should().Be("Updated content");
        loaded.MiniatureName.Should().Be("Updated miniature");
        loaded.PaintsUsed.Should().Be("Updated paint list");
        loaded.Techniques.Should().Be("Updated recipe notes");
        loaded.Difficulty.Should().Be("Display");
        loaded.TimeSpent.Should().Be("12 hours");
        loaded.FeedbackQuestion.Should().Be("Where should I glaze?");
        loaded.InspiredBy.Should().Be("A local class");
        loaded.Images.Should().BeEquivalentTo(created.Images, options => options.WithStrictOrdering());
        loaded.ImageUrl.Should().Be(created.ImageUrl);
        loaded.Tags.Select(tag => tag.Name).Should().Equal("Glazing", "Weathering");
    }

    [Fact]
    public async Task DeleteAsync_WhenPostDoesNotExist_ThrowsNotFoundException()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.DeleteAsync(42, "user-1");

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Post not found.");
    }

    [Fact]
    public async Task DeleteAsync_WhenPostBelongsToUser_SoftDeletesPost()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.DeleteAsync(post.Id, user.Id);

        result.Should().BeTrue();
        var storedPost = await context.Posts.SingleAsync();
        storedPost.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_WhenPostHasImageStorageMetadata_DeletesStoredArtifacts()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        var storedImageId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        post.Images.Add(new PostImage
        {
            Id = 101,
            PostId = post.Id,
            ImageUrl = "https://test.local/processed/max.jpg",
            StoredImageId = storedImageId
        });
        post.Images.Add(new PostImage
        {
            Id = 102,
            PostId = post.Id,
            ImageUrl = "https://test.local/uploads/image.jpg",
            ThumbnailUrl = "https://test.local/uploads/thumb.jpg",
            ImageStorageKey = "1_0_image.jpg",
            ThumbnailStorageKey = "1_0_thumb.jpg"
        });
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var imageService = new StubImageService();
        var imageStore = new StubImageStore();
        var service = CreateService(context, imageService, imageStore);

        var result = await service.DeleteAsync(post.Id, user.Id);

        result.Should().BeTrue();
        imageService.DeletedFileNames.Should().BeEquivalentTo(new[] { "1_0_image.jpg", "1_0_thumb.jpg" });
        imageStore.DeletedImages.Should().ContainSingle().Which.Should().Be((CreateStoragePostId(post.Id), storedImageId));
    }

    [Fact]
    public async Task DeleteAsync_WhenImageCleanupFails_StillSoftDeletesPost()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        post.Images.Add(new PostImage
        {
            Id = 101,
            PostId = post.Id,
            ImageUrl = "https://test.local/processed/max.jpg",
            StoredImageId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            ImageStorageKey = "1_0_image.jpg"
        });
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var imageService = new StubImageService(throwOnDelete: true);
        var imageStore = new StubImageStore(throwOnDelete: true);
        var service = CreateService(context, imageService, imageStore);

        var result = await service.DeleteAsync(post.Id, user.Id);

        result.Should().BeTrue();
        var storedPost = await context.Posts.SingleAsync();
        storedPost.IsDeleted.Should().BeTrue();
        imageService.DeletedFileNames.Should().ContainSingle().Which.Should().Be("1_0_image.jpg");
        imageStore.DeletedImages.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenPipelineEnabled_PersistsStoredImageId()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var imageStore = new StubImageStore();
        var service = CreateService(context, imageStore: imageStore);
        var dto = new CreateImagePostDto
        {
            Title = "Pipeline post",
            Content = "Post content",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "photo.jpg", "image/jpeg")
            }
        };

        await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        imageStore.SavedImages.Should().ContainSingle();
        var savedImage = imageStore.SavedImages.Single();
        var storedImage = await context.PostImages.SingleAsync();
        storedImage.StoredImageId.Should().Be(savedImage.ImageId);
        storedImage.ImageStorageKey.Should().Be(savedImage.PostId.ToString("D"));
        storedImage.ThumbnailStorageKey.Should().BeNull();
        await service.DeleteAsync(storedImage.PostId, user.Id);
        imageStore.DeletedImages.Should().ContainSingle().Which.Should().Be(savedImage);
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenRecipeFieldsAreProvided_PersistsRecipeFields()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var imageStore = new StubImageStore();
        var service = CreateService(context, imageStore: imageStore);
        var dto = new CreateImagePostDto
        {
            Title = "Pipeline post",
            Content = "Post content",
            MiniatureName = "Crimson Captain",
            PaintsUsed = "Khorne Red, Evil Sunz Scarlet",
            Techniques = "Layer, glaze, edge highlight",
            Difficulty = "Intermediate",
            TimeSpent = "5 hours",
            FeedbackQuestion = "  Are the highlights clear? ",
            InspiredBy = " A painting group  ",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "photo.jpg", "image/jpeg")
            }
        };

        var result = await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        result.MiniatureName.Should().Be(dto.MiniatureName);
        result.PaintsUsed.Should().Be(dto.PaintsUsed);
        result.Techniques.Should().Be(dto.Techniques);
        result.Difficulty.Should().Be(dto.Difficulty);
        result.TimeSpent.Should().Be(dto.TimeSpent);
        result.FeedbackQuestion.Should().Be("Are the highlights clear?");
        result.InspiredBy.Should().Be("A painting group");
        var storedPost = await context.Posts.SingleAsync();
        storedPost.MiniatureName.Should().Be(dto.MiniatureName);
        storedPost.PaintsUsed.Should().Be(dto.PaintsUsed);
        storedPost.Techniques.Should().Be(dto.Techniques);
        storedPost.Difficulty.Should().Be(dto.Difficulty);
        storedPost.TimeSpent.Should().Be(dto.TimeSpent);
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenPipelineDisabled_PersistsLegacyStorageKeys()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var legacyStore = new StubImageService();
        var service = CreateService(context, imageService: legacyStore, imageOptions: new ImagesOptions { Enabled = false });
        var dto = new CreateImagePostDto
        {
            Title = "Legacy post",
            Content = "Post content",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "photo.jpg", "image/jpeg")
            },
            Thumbnails = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 4, 5, 6 }, "thumb.jpg", "image/jpeg")
            }
        };

        var result = await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        var storedImage = await context.PostImages.SingleAsync();
        storedImage.StoredImageId.Should().BeNull();
        storedImage.ImageStorageKey.Should().MatchRegex(@"^post-[a-f0-9]{32}-0-image-[a-f0-9]{32}\.jpg$");
        var batch = storedImage.ImageStorageKey!.Split('-')[1];
        storedImage.ThumbnailStorageKey.Should().StartWith($"post-{batch}-0-thumb-").And.EndWith(".jpg");
        storedImage.ImageStorageKey.Should().NotContain("photo");
        storedImage.ThumbnailStorageKey.Should().NotContain("thumb.jpg");
        await service.DeleteAsync(result.Id, user.Id);
        legacyStore.DeletedFileNames.Should().BeEquivalentTo(new[] { storedImage.ImageStorageKey, storedImage.ThumbnailStorageKey });
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenPipelineDisabledAndImageFileNameIsUnsafe_ThrowsDomainValidationException()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, imageOptions: new ImagesOptions { Enabled = false });
        var dto = new CreateImagePostDto
        {
            Title = "Legacy post",
            Content = "Post content",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "../photo.jpg", "image/jpeg")
            }
        };

        var act = async () => await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<DomainValidationException>();
        ex.Which.Errors.Should().ContainKey("Images");
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenPipelineDisabledAndImageMimeTypeIsUnsupported_ThrowsUnsupportedImageContentTypeException()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, imageOptions: new ImagesOptions { Enabled = false });
        var dto = new CreateImagePostDto
        {
            Title = "Legacy post",
            Content = "Post content",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "photo.heic", "image/heic")
            }
        };

        var act = async () => await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        await act.Should().ThrowAsync<UnsupportedImageContentTypeException>();
    }

    [Fact]
    public async Task CreateWithImagesAsync_WhenPipelineDisabledAndThumbnailMimeTypeIsUnsupported_ThrowsUnsupportedImageContentTypeException()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, imageOptions: new ImagesOptions { Enabled = false });
        var dto = new CreateImagePostDto
        {
            Title = "Legacy post",
            Content = "Post content",
            Images = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 1, 2, 3 }, "photo.jpg", "image/jpeg")
            },
            Thumbnails = new List<IFormFile>
            {
                CreateFormFile(new byte[] { 4, 5, 6 }, "thumb.txt", "text/plain")
            }
        };

        var act = async () => await service.CreateWithImagesAsync(user.Id, dto, CancellationToken.None);

        await act.Should().ThrowAsync<UnsupportedImageContentTypeException>();
    }

    [Fact]
    public async Task AddImagesAsync_WhenPostHasMaxImages_DoesNotExceedLimit()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id, imageCount: 4);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var newImages = TestData.CreateImages(3, "extra").ToList();
        var existingImageUrls = post.Images.Select(i => i.ImageUrl).ToList();

        var result = await service.AddImagesAsync(post.Id, newImages);

        // Capped at 8 total
        result.Should().HaveCount(7);

        // No duplicate IDs or URLs
        result.Should().OnlyHaveUniqueItems(i => i.Id);
        result.Select(i => i.ImageUrl).Should().OnlyHaveUniqueItems();

        // Content check: all existing + all new images while still below the cap
        result.Select(i => i.ImageUrl)
            .Should().BeEquivalentTo(existingImageUrls.Concat(newImages.Select(image => image.ImageUrl)));

        // DB state mirrors expectations
        var storedPost = await context.Posts.Include(p => p.Images).SingleAsync();
        storedPost.Images.Should().HaveCount(7);
        storedPost.Images.Select(i => i.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task PostImageAttachmentService_AddImagesAsync_WhenPostHasCapacity_AddsImagesAndReturnsOrderedDtos()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id, imageCount: 1);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var attachmentService = CreateImageAttachmentService(context);
        var newImages = TestData.CreateImages(2, "extra").ToList();
        var existingImageUrls = post.Images.OrderBy(image => image.Id).Select(image => image.ImageUrl).ToList();

        var result = await attachmentService.AddImagesAsync(post.Id, newImages);

        result.Should().HaveCount(3);
        result.Select(image => image.ImageUrl).Should().Equal(
            existingImageUrls.Concat(newImages.Select(image => image.ImageUrl)));

        var storedPost = await context.Posts.Include(p => p.Images).SingleAsync();
        storedPost.Images.Should().HaveCount(3);
    }

    [Fact]
    public async Task ExistsAsync_WhenActivePostExists_ReturnsTrue()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var exists = await service.ExistsAsync(post.Id);

        exists.Should().BeTrue();
    }

    [Fact]
    public async Task ExistsAsync_WhenPostIsMissingOrDeleted_ReturnsFalse()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var deletedPost = TestData.CreatePost(1, user.Id, isDeleted: true);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(deletedPost);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var missingExists = await service.ExistsAsync(999);
        var deletedExists = await service.ExistsAsync(deletedPost.Id);

        missingExists.Should().BeFalse();
        deletedExists.Should().BeFalse();
    }

    [Fact]
    public async Task GetAllAsync_WhenIncludeDeletedTrue_ReturnsVisibleAndHiddenPosts()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var visiblePost = TestData.CreatePost(10, user.Id, isDeleted: false);
        var hiddenPost = TestData.CreatePost(11, user.Id, isDeleted: true);
        await context.Users.AddAsync(user);
        await context.Posts.AddRangeAsync(visiblePost, hiddenPost);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetAllAsync(1, 10, includeDeleted: true, deletedOnly: false);

        result.Items.Should().HaveCount(2);
        result.Items.Should().Contain(item => item.Id == visiblePost.Id && !item.IsDeleted);
        result.Items.Should().Contain(item => item.Id == hiddenPost.Id && item.IsDeleted);
    }

    [Fact]
    public async Task GetAllAsync_WhenDeletedOnlyTrue_ReturnsOnlyHiddenPosts()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var visiblePost = TestData.CreatePost(20, user.Id, isDeleted: false);
        var hiddenPost = TestData.CreatePost(21, user.Id, isDeleted: true);
        await context.Users.AddAsync(user);
        await context.Posts.AddRangeAsync(visiblePost, hiddenPost);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetAllAsync(1, 10, includeDeleted: true, deletedOnly: true);

        result.Items.Should().ContainSingle();
        result.Items.Single().Id.Should().Be(hiddenPost.Id);
        result.Items.Single().IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Backfill_LegacyImages_AreUpdatedOnceAndDeletedWithThePost()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("legacy-painter");
        var post = TestData.CreatePost(1, user.Id);
        var image = new PostImage { ImageUrl = "/uploads/images/old.png", ImageStorageKey = "old.png" };
        post.Images.Add(image);
        context.Users.Add(user);
        context.Posts.Add(post);
        await context.SaveChangesAsync();
        var storage = new StubImageService();
        var job = new PostImageBackfill(context, storage, new StubImageProcessor());

        (await job.RunAsync(CancellationToken.None)).Should().Be(1);
        (await job.RunAsync(CancellationToken.None)).Should().Be(0);
        image.ImageUrl.Should().Be("/uploads/images/old.png");
        image.Width.Should().Be(1);
        image.Height.Should().Be(1);
        var service = CreateService(context, imageService: storage);
        var row = (await service.GetAllAsync(1, 9)).Items.Single();
        row.PreviewUrl.Should().EndWith($"old.png.rp-{image.Id}-preview.jpg");
        row.ThumbnailUrl.Should().EndWith($"old.png.rp-{image.Id}-thumb.jpg");
        row.Width.Should().Be(1);
        row.Height.Should().Be(1);
        await service.DeleteAsync(post.Id, user.Id);
        storage.DeletedFileNames.Should().BeEquivalentTo(new[]
        {
            "old.png", $"old.png.rp-{image.Id}-thumb.jpg", $"old.png.rp-{image.Id}-preview.jpg"
        });
    }

    [Fact]
    public void Snippet_StopsAtAWordAndPreservesShortStories()
    {
        PostDtoMapper.Snippet("Finishing touches").Should().Be("Finishing touches");
        var start = new string('a', 95);
        PostDtoMapper.Snippet(start + " weathering").Should().Be(start + "…");
    }

    [Fact]
    public async Task GetAllAsync_WhenPostHasThumbnail_ReturnsSummaryThumbnailUrl()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(24, user.Id, imageCount: 1);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetAllAsync(1, 10);

        result.Items.Should().ContainSingle();
        result.Items.Single().ImageUrl.Should().Be("https://img/24/0");
        result.Items.Single().ThumbnailUrl.Should().Be("https://thumb/24/0");
    }

    [Fact]
    public async Task GetAllAsync_WhenLegacyLocalImageHasNoThumbnail_ReturnsThumbnailEndpoint()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(25, user.Id);
        post.Images.Add(new MiniPainterHub.Server.Entities.PostImage
        {
            PostId = post.Id,
            ImageUrl = "/uploads/images/seed-post-01.png",
            PreviewUrl = "/uploads/images/seed-post-01.png",
            ThumbnailUrl = "/uploads/images/seed-post-01.png"
        });
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetAllAsync(1, 10);

        result.Items.Should().ContainSingle();
        result.Items.Single().ThumbnailUrl.Should().Be("/api/images/thumbnail?url=%2Fuploads%2Fimages%2Fseed-post-01.png");
    }

    [Fact]
    public async Task GetTopPostsAsync_ReturnsMostLikedRecentPostsWithinLimit()
    {
        await using var context = AppDbContextFactory.Create();
        var author = TestData.CreateUser("author-1");
        var liker1 = TestData.CreateUser("liker-1");
        var liker2 = TestData.CreateUser("liker-2");
        var recentLow = TestData.CreatePost(30, author.Id);
        recentLow.CreatedUtc = DateTime.UtcNow.AddDays(-1);
        var recentHigh = TestData.CreatePost(31, author.Id);
        recentHigh.CreatedUtc = DateTime.UtcNow.AddDays(-2);
        var oldHigh = TestData.CreatePost(32, author.Id);
        oldHigh.CreatedUtc = DateTime.UtcNow.AddDays(-90);
        await context.Users.AddRangeAsync(author, liker1, liker2);
        await context.Posts.AddRangeAsync(recentLow, recentHigh, oldHigh);
        await context.Likes.AddRangeAsync(
            new MiniPainterHub.Server.Entities.Like { PostId = recentHigh.Id, UserId = liker1.Id },
            new MiniPainterHub.Server.Entities.Like { PostId = recentHigh.Id, UserId = liker2.Id },
            new MiniPainterHub.Server.Entities.Like { PostId = oldHigh.Id, UserId = liker1.Id },
            new MiniPainterHub.Server.Entities.Like { PostId = oldHigh.Id, UserId = liker2.Id });
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetTopPostsAsync(count: 1, TimeSpan.FromDays(30));

        result.Should().ContainSingle();
        result.Single().Id.Should().Be(recentHigh.Id);
        result.Single().LikeCount.Should().Be(2);
    }

    [Theory]
    [InlineData(0, 30, "count")]
    [InlineData(21, 30, "count")]
    [InlineData(5, 0, "lookbackDays")]
    [InlineData(5, 366, "lookbackDays")]
    public async Task GetTopPostsAsync_WhenArgumentsAreInvalid_ThrowsDomainValidationException(
        int count,
        int lookbackDays,
        string expectedKey)
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetTopPostsAsync(count, TimeSpan.FromDays(lookbackDays));

        var exception = await act.Should().ThrowAsync<DomainValidationException>();
        exception.Which.Errors.Should().ContainKey(expectedKey);
    }

    private static PostService CreateService(
        AppDbContext context,
        StubImageService? imageService = null,
        StubImageStore? imageStore = null,
        ImagesOptions? imageOptions = null)
    {
        var attachmentService = CreateImageAttachmentService(context, imageService, imageStore, imageOptions);
        return new PostService(
            context,
            attachmentService);
    }

    private static PostImageAttachmentService CreateImageAttachmentService(
        AppDbContext context,
        StubImageService? imageService = null,
        StubImageStore? imageStore = null,
        ImagesOptions? imageOptions = null)
    {
        return new PostImageAttachmentService(
            context,
            imageService ?? new StubImageService(),
            new StubImageProcessor(),
            imageStore ?? new StubImageStore(),
            Microsoft.Extensions.Options.Options.Create(imageOptions ?? new ImagesOptions()),
            NullLogger<PostImageAttachmentService>.Instance);
    }

    private sealed class StubImageService : IImageService
    {
        private readonly bool _throwOnDelete;

        public StubImageService(bool throwOnDelete = false)
        {
            _throwOnDelete = throwOnDelete;
        }

        public List<string> DeletedFileNames { get; } = new();

        public Task DeleteAsync(string fileName)
        {
            DeletedFileNames.Add(fileName);
            if (_throwOnDelete)
            {
                throw new InvalidOperationException("Delete failed.");
            }

            return Task.CompletedTask;
        }

        public Task<Stream> DownloadAsync(string fileName) => Task.FromResult<Stream>(Stream.Null);

        public Task<string> UploadAsync(Stream fileStream, string fileName) => Task.FromResult($"https://test.local/{fileName}");
    }

    private sealed class StubImageProcessor : IImageProcessor
    {
        public Task<ImageVariants> ProcessAsync(Stream stream, string? contentType, CancellationToken ct)
        {
            var variant = new ImageVariant(new byte[] { 1 }, "image/jpeg", "jpg", 1, 1);
            return Task.FromResult(new ImageVariants(variant, variant, variant));
        }
    }

    private sealed class StubImageStore : IImageStore
    {
        private readonly bool _throwOnDelete;

        public StubImageStore(bool throwOnDelete = false)
        {
            _throwOnDelete = throwOnDelete;
        }

        public List<(Guid PostId, Guid ImageId)> DeletedImages { get; } = new();

        public List<(Guid PostId, Guid ImageId)> SavedImages { get; } = new();

        public Task<ImageStoreResult> SaveAsync(Guid postId, Guid imageId, ImageVariants variants, CancellationToken ct)
        {
            SavedImages.Add((postId, imageId));
            var baseUrl = $"https://test.local/{postId:D}/";
            return Task.FromResult(new ImageStoreResult(
                baseUrl + $"{imageId:D}_max.jpg",
                baseUrl + $"{imageId:D}_preview.jpg",
                baseUrl + $"{imageId:D}_thumb.jpg"));
        }

        public Task DeleteAsync(Guid postId, Guid imageId, CancellationToken ct)
        {
            DeletedImages.Add((postId, imageId));
            if (_throwOnDelete)
            {
                throw new InvalidOperationException("Delete failed.");
            }

            return Task.CompletedTask;
        }
    }

    private static Guid CreateStoragePostId(int postId) =>
        new(postId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static IFormFile CreateFormFile(byte[] bytes, string fileName, string contentType)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "images", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

}

