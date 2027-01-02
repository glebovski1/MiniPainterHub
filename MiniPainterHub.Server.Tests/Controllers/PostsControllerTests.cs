using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Identity;
using MiniPainterHub.Server.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.Server.Tests.Controllers;

public class PostsControllerTests
{
    [Fact]
    public async Task GetAll_WhenAnonymous_ReturnsPagedPostsContract()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedPostAsync(factory, 300, "post-user", "Landscape", "Painted mountain", tags: new[] { "glazing", "display" });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/posts?page=1&pageSize=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<PostSummaryDto>>();
        body.Should().NotBeNull();
        body!.TotalCount.Should().Be(1);
        body.PageNumber.Should().Be(1);
        body.PageSize.Should().Be(10);
        body.Items.Should().ContainSingle();
        body.Items.Single().Title.Should().Be("Landscape");
        body.Items.Single().AuthorId.Should().Be("post-user");
        body.Items.Single().Tags.Select(t => t.Name).Should().Equal("display", "glazing");
    }

    [Fact]
    public async Task GetAll_ReturnsNewestPostsFirst()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        var now = DateTime.UtcNow;
        await SeedPostAsync(factory, 311, "post-user", "Base coat", "First layer", createdUtc: now.AddDays(-2));
        await SeedPostAsync(factory, 310, "post-user", "Highlights", "Last layer", createdUtc: now);
        await SeedPostAsync(factory, 312, "post-user", "Shading", "Middle layer", createdUtc: now.AddDays(-1));
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<PagedResult<PostSummaryDto>>("/api/posts");

        body.Should().NotBeNull();
        body!.Items.Select(post => post.Id).Should().Equal(310, 312, 311);
    }

    [Fact]
    public async Task GetAll_WhenAnonymousRequestsHiddenPosts_ReturnsForbidden()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/posts?page=1&pageSize=10&includeDeleted=true");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetAll_WhenModeratorRequestsHiddenOnly_ReturnsDeletedPosts()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "mod-user", "mod-user");
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedPostAsync(factory, 304, "post-user", "Visible", "Visible content", isDeleted: false);
        await SeedPostAsync(factory, 305, "post-user", "Hidden", "Hidden content", isDeleted: true);
        using var client = factory.CreateAuthenticatedClient("mod-user", "mod-user", "Moderator");

        var response = await client.GetAsync("/api/posts?page=1&pageSize=10&deletedOnly=true");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<PagedResult<PostSummaryDto>>();
        body.Should().NotBeNull();
        body!.Items.Should().ContainSingle();
        body.Items.Single().Id.Should().Be(305);
        body.Items.Single().IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task GetTop_WhenAnonymous_ReturnsLimitedRecentPosts()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedUserAsync(factory, "liker-1", "liker-1");
        await SeedUserAsync(factory, "liker-2", "liker-2");
        await SeedPostAsync(factory, 306, "post-user", "Low", "Low content", createdUtc: DateTime.UtcNow.AddDays(-1));
        await SeedPostAsync(factory, 307, "post-user", "High", "High content", createdUtc: DateTime.UtcNow.AddDays(-2));
        await SeedPostAsync(factory, 308, "post-user", "Old", "Old content", createdUtc: DateTime.UtcNow.AddDays(-90));
        await factory.ExecuteDbContextAsync(async db =>
        {
            await db.Likes.AddRangeAsync(
                new Like { PostId = 307, UserId = "liker-1", CreatedAt = DateTime.UtcNow },
                new Like { PostId = 307, UserId = "liker-2", CreatedAt = DateTime.UtcNow },
                new Like { PostId = 308, UserId = "liker-1", CreatedAt = DateTime.UtcNow },
                new Like { PostId = 308, UserId = "liker-2", CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/posts/top?count=1&lookbackDays=30");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<IReadOnlyList<PostSummaryDto>>();
        body.Should().NotBeNull();
        var post = body!.Should().ContainSingle().Subject;
        post.Id.Should().Be(307);
        post.LikeCount.Should().Be(2);
    }

    [Fact]
    public async Task GetTop_WhenQueryIsInvalid_ReturnsBadRequest()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/posts/top?count=100&lookbackDays=30");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetById_WhenAnonymous_ReturnsPostContract()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedPostAsync(factory, 301, "post-user", "Portrait", "Painted portrait", tags: new[] { "display", "airbrush" });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/posts/301");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<PostDto>();
        body.Should().NotBeNull();
        body!.Id.Should().Be(301);
        body.Title.Should().Be("Portrait");
        body.CreatedById.Should().Be("post-user");
        body.AuthorName.Should().Be("post-user");
        body.Tags.Select(t => t.Name).Should().Equal("airbrush", "display");
    }

    [Fact]
    public async Task GetViewer_WhenOwnerAuthenticated_ReturnsImagesAndAuthorMarks()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "viewer-user", "viewer-user");
        await factory.ExecuteDbContextAsync(async db =>
        {
            var post = new Post
            {
                Id = 390,
                Title = "Viewer post",
                Content = "Viewer content",
                CreatedById = "viewer-user",
                CreatedUtc = DateTime.UtcNow,
                UpdatedUtc = DateTime.UtcNow
            };

            var image = new PostImage
            {
                Id = 391,
                PostId = post.Id,
                ImageUrl = "https://img/viewer/max.png",
                PreviewUrl = "https://img/viewer/preview.png",
                ThumbnailUrl = "https://img/viewer/thumb.png",
                Width = 1600,
                Height = 900
            };

            var authorMark = new ImageAuthorMark
            {
                Id = 392,
                PostImageId = image.Id,
                CreatedByUserId = "viewer-user",
                NormalizedX = 0.2m,
                NormalizedY = 0.8m,
                Tag = "Light",
                Message = "Push the highlight here.",
                CreatedUtc = DateTime.UtcNow,
                UpdatedUtc = DateTime.UtcNow
            };

            await db.Posts.AddAsync(post);
            await db.PostImages.AddAsync(image);
            await db.ImageAuthorMarks.AddAsync(authorMark);
            await db.SaveChangesAsync();
        });

        using var client = factory.CreateAuthenticatedClient("viewer-user", "viewer-user");

        var response = await client.GetAsync("/api/posts/390/viewer");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<PostViewerDto>();
        body.Should().NotBeNull();
        body!.PostId.Should().Be(390);
        body.CanManageAuthorMarks.Should().BeTrue();
        body.CanAttachCommentMark.Should().BeTrue();
        body.Images.Should().ContainSingle();
        body.Images.Single().Width.Should().Be(1600);
        body.AuthorMarks.Should().ContainSingle();
        body.AuthorMarks.Single().Tag.Should().Be("Light");
    }

    [Fact]
    public async Task Create_WhenAuthenticated_ReturnsCreatedAndPersistsPost()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        using var client = factory.CreateAuthenticatedClient("post-user", "post-user");

        var response = await client.PostAsJsonAsync("/api/posts", new CreatePostDto
        {
            Title = "New post title",
            Content = "New post content",
            Tags = new List<string> { "Glazing", "NMM" }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<PostDto>();
        body.Should().NotBeNull();
        body!.Title.Should().Be("New post title");
        body.CreatedById.Should().Be("post-user");
        body.Tags.Select(t => t.Name).Should().Equal("Glazing", "NMM");

        await factory.ExecuteDbContextAsync(async db =>
        {
            (await db.Posts.CountAsync()).Should().Be(1);
            var post = await db.Posts.SingleAsync();
            post.Title.Should().Be("New post title");
            var postTags = await db.PostTags.Include(pt => pt.Tag).ToListAsync();
            postTags.Should().HaveCount(2);
            postTags.Select(pt => pt.Tag.DisplayName).Should().Equal("Glazing", "NMM");
        });
    }

    [Fact]
    public async Task Update_WhenOwnerAuthenticated_ReturnsNoContentAndUpdatesPost()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedPostAsync(factory, 302, "post-user", "Before", "Before content");
        using var client = factory.CreateAuthenticatedClient("post-user", "post-user");

        var response = await client.PutAsJsonAsync("/api/posts/302", new UpdatePostDto
        {
            Title = "After",
            Content = "After content"
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await factory.ExecuteDbContextAsync(async db =>
        {
            var post = await db.Posts.FindAsync(302);
            post.Should().NotBeNull();
            post!.Title.Should().Be("After");
            post.Content.Should().Be("After content");
        });
    }

    [Fact]
    public async Task Delete_WhenOwnerAuthenticated_ReturnsNoContentAndSoftDeletesPost()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        await SeedUserAsync(factory, "post-user", "post-user");
        await SeedPostAsync(factory, 303, "post-user", "Delete me", "Delete content");
        using var client = factory.CreateAuthenticatedClient("post-user", "post-user");

        var response = await client.DeleteAsync("/api/posts/303");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await factory.ExecuteDbContextAsync(async db =>
        {
            var post = await db.Posts.FindAsync(303);
            post.Should().NotBeNull();
            post!.IsDeleted.Should().BeTrue();
        });
    }

    private static Task SeedUserAsync(
        IntegrationTestApplicationFactory factory,
        string userId,
        string userName)
    {
        return factory.ExecuteDbContextAsync(async db =>
        {
            await db.Users.AddAsync(new ApplicationUser
            {
                Id = userId,
                UserName = userName,
                Email = $"{userName}@example.test"
            });
            await db.SaveChangesAsync();
        });
    }

    private static Task SeedPostAsync(
        IntegrationTestApplicationFactory factory,
        int postId,
        string userId,
        string title,
        string content,
        bool isDeleted = false,
        IEnumerable<string>? tags = null,
        DateTime? createdUtc = null)
    {
        return factory.ExecuteDbContextAsync(async db =>
        {
            var post = new Post
            {
                Id = postId,
                Title = title,
                Content = content,
                CreatedById = userId,
                CreatedUtc = createdUtc ?? DateTime.UtcNow,
                UpdatedUtc = createdUtc ?? DateTime.UtcNow,
                IsDeleted = isDeleted
            };

            await db.Posts.AddAsync(post);
            await db.SaveChangesAsync();

            if (tags is null)
            {
                return;
            }

            foreach (var tagName in tags)
            {
                var trimmed = tagName.Trim();
                var normalized = trimmed.ToLowerInvariant();
                var tag = new Tag
                {
                    DisplayName = trimmed,
                    NormalizedName = normalized,
                    Slug = normalized.Replace(' ', '-'),
                    CreatedUtc = DateTime.UtcNow
                };

                await db.Tags.AddAsync(tag);
                await db.SaveChangesAsync();
                await db.PostTags.AddAsync(new PostTag { PostId = postId, TagId = tag.Id });
            }

            await db.SaveChangesAsync();
        });
    }
}
