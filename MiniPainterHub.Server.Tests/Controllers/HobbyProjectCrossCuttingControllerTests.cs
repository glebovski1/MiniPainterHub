using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Identity;
using MiniPainterHub.Server.Tests.Infrastructure;
using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace MiniPainterHub.Server.Tests.Controllers;

public sealed class HobbyProjectCrossCuttingControllerTests
{
    [Fact]
    public async Task CommentCounts_MatchPublicThreadAcrossCachedListsAndModeration()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var projectId = await SeedProjectAsync(factory, "artist", "Glazing");
        await SeedUserAsync(factory, "reader", "reader");
        await SeedUserAsync(factory, "staff", "staff");
        using var guest = factory.CreateClient();
        using var reader = factory.CreateAuthenticatedClient("reader", "reader");
        using var staff = factory.CreateAuthenticatedClient("staff", "staff", "Moderator");
        var id = 0;
        await factory.ExecuteDbContextAsync(async db =>
        {
            id = (await db.Posts.SingleAsync()).Id;
            db.Follows.Add(new Follow { FollowerUserId = "reader", FollowedUserId = "artist" });
            await db.SaveChangesAsync();
        });

        async Task CheckAsync(int expected)
        {
            var thread = await guest.GetFromJsonAsync<PagedResult<CommentDto>>($"/api/posts/{id}/comments?pageSize=1");
            thread!.TotalCount.Should().Be(expected);
            foreach (var path in new[] { "/api/posts", "/api/posts/by-user/artist", "/api/search/posts?q=glazing" })
            {
                var page = await guest.GetFromJsonAsync<PagedResult<PostSummaryDto>>(path);
                page!.Items.Single().CommentCount.Should().Be(expected, path);
            }
            var top = await guest.GetFromJsonAsync<PostSummaryDto[]>("/api/posts/top");
            top!.Single().CommentCount.Should().Be(expected);
            var overview = await guest.GetFromJsonAsync<SearchOverviewDto>("/api/search/overview?q=glazing");
            overview!.Posts.Single().CommentCount.Should().Be(expected);
            var following = await reader.GetFromJsonAsync<PagedResult<PostSummaryDto>>("/api/feed/following");
            following!.Items.Single().CommentCount.Should().Be(expected);
            foreach (var view in new[] { "diary", "showcase" })
            {
                var entries = await guest.GetFromJsonAsync<PagedResult<HobbyProjectEntryDto>>($"/api/projects/{projectId}/{view}");
                entries!.Items.Single().Post.CommentCount.Should().Be(expected, view);
            }
        }

        async Task<int> AddAsync(string text)
        {
            var response = await reader.PostAsJsonAsync($"/api/posts/{id}/comments", new CreateCommentDto { PostId = id, Text = text });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<CommentDto>())!.Id;
        }

        var first = await AddAsync("First layer");
        var second = await AddAsync("Second layer");
        await CheckAsync(2);
        (await reader.DeleteAsync($"/api/comments/{first}")).EnsureSuccessStatusCode();
        await CheckAsync(1);
        var reason = new ModerationActionRequestDto { Reason = "Review comment visibility" };
        (await staff.PostAsJsonAsync($"/api/moderation/comments/{second}/hide", reason)).EnsureSuccessStatusCode();
        await CheckAsync(0);
        (await staff.PostAsJsonAsync($"/api/moderation/comments/{second}/restore", reason)).EnsureSuccessStatusCode();
        await CheckAsync(1);
        await AddAsync("Final coat");
        await CheckAsync(2);
    }

    [Fact]
    public async Task PublicPosts_RespectProjectVisibilityAcrossCachedAndFreshReads()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var id = await SeedProjectAsync(factory, "artist", "Glazing");
        await SeedUserAsync(factory, "reader", "reader");
        await SeedUserAsync(factory, "staff", "staff");
        using var guest = factory.CreateClient();
        using var owner = factory.CreateAuthenticatedClient("artist", "artist");
        using var member = factory.CreateAuthenticatedClient("reader", "reader");
        using var staff = factory.CreateAuthenticatedClient("staff", "staff", "Moderator");
        const string title = "Private Sentinel";
        var postId = 0;
        await factory.ExecuteDbContextAsync(async db =>
        {
            (await db.HobbyProjects.SingleAsync()).Title = title;
            postId = (await db.Posts.SingleAsync()).Id;
            db.Follows.Add(new Follow { FollowerUserId = "reader", FollowedUserId = "artist" });
            await db.SaveChangesAsync();
        });

        async Task CheckVisibility(bool visible)
        {
            void CheckPost(JsonElement post)
            {
                post.GetProperty("id").GetInt32().Should().Be(postId);
                if (visible)
                {
                    post.GetProperty("project").GetProperty("title").GetString().Should().Be(title);
                    post.GetProperty("project").GetProperty("isPublic").GetBoolean().Should().BeTrue();
                }
                else
                {
                    post.GetRawText().Should().NotContain(title);
                    if (post.TryGetProperty("project", out var project))
                    {
                        project.ValueKind.Should().Be(JsonValueKind.Null);
                    }
                }
            }

            CheckPost((await guest.GetFromJsonAsync<JsonElement>($"/api/posts/{postId}/experience")).GetProperty("post"));
            CheckPost(await guest.GetFromJsonAsync<JsonElement>($"/api/posts/{postId}"));
            CheckPost(await owner.GetFromJsonAsync<JsonElement>($"/api/posts/{postId}"));
            CheckPost((await guest.GetFromJsonAsync<JsonElement>("/api/posts/top"))[0]);
            CheckPost((await member.GetFromJsonAsync<JsonElement>("/api/feed/following")).GetProperty("items")[0]);
            foreach (var path in new[] { "/api/posts", "/api/posts/by-user/artist", "/api/search/posts?q=glazing" })
            {
                CheckPost((await guest.GetFromJsonAsync<JsonElement>(path)).GetProperty("items")[0]);
            }
            CheckPost((await guest.GetFromJsonAsync<JsonElement>("/api/search/overview?q=glazing")).GetProperty("posts")[0]);
            foreach (var path in new[] { "/api/projects", "/api/search/projects?q=sentinel", "/api/search/overview?q=sentinel" })
            {
                (await guest.GetStringAsync(path)).Contains(title).Should().Be(visible, path);
            }
            (await guest.GetStringAsync("/sitemap.xml")).Contains($"/projects/{id}</loc>").Should().Be(visible);
            foreach (var suffix in new[] { "", "/diary", "/showcase" })
            {
                var path = $"/api/projects/{id}{suffix}";
                (await member.GetAsync(path)).StatusCode.Should().Be(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound);
                (await owner.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK);
            }
        }

        var reason = new ModerationActionRequestDto { Reason = "review visibility" };
        await CheckVisibility(true);
        (await owner.PostAsync($"/api/projects/{id}/archive", null)).EnsureSuccessStatusCode();
        await CheckVisibility(false);
        (await staff.PostAsJsonAsync($"/api/moderation/projects/{id}/hide", reason)).EnsureSuccessStatusCode();
        await CheckVisibility(false);
        (await owner.PostAsync($"/api/projects/{id}/restore", null)).EnsureSuccessStatusCode();
        await CheckVisibility(false);
        (await staff.GetStringAsync($"/api/moderation/projects/{id}/preview")).Should().Contain(title);
        (await staff.PostAsJsonAsync($"/api/moderation/projects/{id}/restore", reason)).EnsureSuccessStatusCode();
        await CheckVisibility(true);

        foreach (var deleted in new[] { true, false })
        {
            await factory.ExecuteDbContextAsync(async db =>
            {
                (await db.Posts.SingleAsync()).IsDeleted = deleted;
                await db.SaveChangesAsync();
            });
            (await guest.GetStringAsync("/api/projects")).Contains(title).Should().Be(!deleted);
            (await guest.GetStringAsync("/sitemap.xml")).Contains($"/projects/{id}</loc>").Should().Be(!deleted);
        }
        (await owner.DeleteAsync($"/api/projects/{id}/posts/{postId}")).EnsureSuccessStatusCode();
        await CheckVisibility(false);
    }

    [Fact]
    public async Task ReportProject_WhenVisibleProjectHasProgress_PersistsAndMapsQueueTarget()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var projectId = await SeedProjectAsync(factory, "project-owner", "Rusted Sentinel Cohort");
        await SeedUserAsync(factory, "project-reporter", "project-reporter");
        using var reporterClient = factory.CreateAuthenticatedClient("project-reporter", "project-reporter");

        var reportResponse = await reporterClient.PostAsJsonAsync($"/api/reports/projects/{projectId}", new CreateReportRequestDto
        {
            ReasonCode = ReportReasonCodes.Spam
        });

        reportResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var moderatorClient = factory.CreateAuthenticatedClient("project-moderator", "project-moderator", "Moderator");
        var queueResponse = await moderatorClient.GetAsync("/api/reports?targetType=HobbyProject&page=1&pageSize=10");
        queueResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var queue = await queueResponse.Content.ReadFromJsonAsync<PagedResult<ReportQueueItemDto>>();
        var item = queue!.Items.Should().ContainSingle().Subject;
        item.TargetType.Should().Be(ReportTargetTypes.HobbyProject);
        item.TargetSummary.Should().Be("Rusted Sentinel Cohort");
        item.TargetUrl.Should().Be($"/projects/{projectId}");
    }

    [Fact]
    public async Task ReportProject_WhenProjectHasNoVisibleProgress_ReturnsNotFound()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var projectId = await SeedProjectAsync(factory, "empty-owner", "Empty project", includePost: false);
        await SeedUserAsync(factory, "empty-reporter", "empty-reporter");
        using var client = factory.CreateAuthenticatedClient("empty-reporter", "empty-reporter");

        var response = await client.PostAsJsonAsync($"/api/reports/projects/{projectId}", new CreateReportRequestDto
        {
            ReasonCode = ReportReasonCodes.Spam
        });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProjectModeration_WhenModeratorHidesAndRestores_UpdatesPreviewAndAudit()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var projectId = await SeedProjectAsync(factory, "moderated-owner", "Moderated project");
        await SeedUserAsync(factory, "project-mod", "project-mod");
        using var client = factory.CreateAuthenticatedClient("project-mod", "project-mod", "Moderator");

        var hideResponse = await client.PostAsJsonAsync($"/api/moderation/projects/{projectId}/hide", new ModerationActionRequestDto
        {
            Reason = "unsafe metadata"
        });
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var previewResponse = await client.GetAsync($"/api/moderation/projects/{projectId}/preview");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await previewResponse.Content.ReadFromJsonAsync<ModerationHobbyProjectPreviewDto>();
        preview!.IsHidden.Should().BeTrue();
        preview.ModeratedByUserId.Should().Be("project-mod");

        var restoreResponse = await client.PostAsJsonAsync($"/api/moderation/projects/{projectId}/restore", new ModerationActionRequestDto
        {
            Reason = "appeal accepted"
        });
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        await factory.ExecuteDbContextAsync(async db =>
        {
            var project = await db.HobbyProjects.SingleAsync(candidate => candidate.Id == projectId);
            project.IsHidden.Should().BeFalse();
            var audit = await db.ModerationAuditLogs.OrderBy(row => row.Id).ToListAsync();
            audit.Select(row => row.ActionType).Should().Equal("HobbyProjectHide", "HobbyProjectRestore");
            audit.Should().OnlyContain(row => row.TargetType == ReportTargetTypes.HobbyProject);
        });
    }

    [Fact]
    public async Task HideProject_WhenAuthenticatedUserIsNotStaff_ReturnsForbidden()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var projectId = await SeedProjectAsync(factory, "role-owner", "Role protected project");
        using var client = factory.CreateAuthenticatedClient("ordinary-user", "ordinary-user", "User");

        var response = await client.PostAsJsonAsync($"/api/moderation/projects/{projectId}/hide", new ModerationActionRequestDto
        {
            Reason = "not permitted"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SearchProjects_WhenAnonymous_ReturnsOnlyMatchingPublicProjects()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        var visibleId = await SeedProjectAsync(factory, "search-owner", "Winter Cohort");
        await SeedProjectAsync(factory, "hidden-search-owner", "Winter Hidden", isHidden: true);
        await SeedProjectAsync(factory, "empty-search-owner", "Winter Empty", includePost: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/search/projects?q=winter&page=1&pageSize=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<PagedResult<HobbyProjectSummaryDto>>();
        result!.Items.Should().ContainSingle();
        result.Items.Single().Id.Should().Be(visibleId);
        result.Items.Single().IsPublic.Should().BeTrue();
    }

    private static Task SeedUserAsync(
        IntegrationTestApplicationFactory factory,
        string userId,
        string userName) =>
        factory.ExecuteDbContextAsync(async db =>
        {
            if (!await db.Users.AnyAsync(user => user.Id == userId))
            {
                await db.Users.AddAsync(new ApplicationUser
                {
                    Id = userId,
                    UserName = userName,
                    Email = $"{userName}@example.test",
                    EmailConfirmed = true
                });
                await db.SaveChangesAsync();
            }
        });

    private static async Task<int> SeedProjectAsync(
        IntegrationTestApplicationFactory factory,
        string ownerUserId,
        string title,
        bool includePost = true,
        bool isHidden = false)
    {
        var projectId = 0;
        await factory.ExecuteDbContextAsync(async db =>
        {
            var owner = new ApplicationUser
            {
                Id = ownerUserId,
                UserName = ownerUserId,
                Email = $"{ownerUserId}@example.test",
                EmailConfirmed = true,
                Profile = new Profile
                {
                    UserId = ownerUserId,
                    DisplayName = ownerUserId
                }
            };
            db.Users.Add(owner);

            Post? post = null;
            if (includePost)
            {
                post = new Post
                {
                    Title = $"{title} progress",
                    Content = "Visible progress post",
                    CreatedById = ownerUserId,
                    CreatedBy = owner,
                    CreatedUtc = DateTime.UtcNow.AddDays(-1),
                    UpdatedUtc = DateTime.UtcNow.AddDays(-1)
                };
                db.Posts.Add(post);
                await db.SaveChangesAsync();
            }

            var project = new HobbyProject
            {
                OwnerUserId = ownerUserId,
                OwnerUser = owner,
                Title = title,
                Description = "A searchable hobby project.",
                Kind = HobbyProjectKinds.Army,
                Status = HobbyProjectStatuses.InProgress,
                CreatedUtc = DateTime.UtcNow.AddDays(-2),
                UpdatedUtc = DateTime.UtcNow,
                IsHidden = isHidden
            };
            if (post is not null)
            {
                project.Entries.Add(new HobbyProjectEntry
                {
                    Project = project,
                    Post = post,
                    PostId = post.Id,
                    LinkedUtc = post.CreatedUtc,
                    ShowcaseOrder = 1
                });
            }

            db.HobbyProjects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;
        });

        return projectId;
    }
}
