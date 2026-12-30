using Bunit;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages;

public class FollowingFeedTests : BunitContext
{
    [Fact]
    public void RendersPostsFromFollowingFeed()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddModerationStub();
        this.AddFollowStub();
        this.AddPostStub(new StubPostService
        {
            GetFollowingFeedHandler = (_, _) => Task.FromResult(
                new ApiResult<PagedResult<PostSummaryDto>>(
                    true,
                    HttpStatusCode.OK,
                    new PagedResult<PostSummaryDto>
                    {
                        Items = new[]
                        {
                            new PostSummaryDto
                            {
                                Id = 1,
                                Title = "Followed post",
                                Snippet = "Snippet",
                                AuthorId = "target-user",
                                AuthorName = "Target Painter"
                            }
                        },
                        PageNumber = 1,
                        PageSize = 9,
                        TotalCount = 1
                    }))
        });

        var cut = Render<FollowingFeed>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Following feed");
            cut.Markup.Should().Contain("Followed post");
        });
    }

    [Theory]
    [InlineData(false, "You don't follow anyone yet", "Find painters", "/search")]
    [InlineData(true, "Nothing new from painters you follow", "See everyone's posts", "/")]
    public void WhenFollowingFeedIsEmpty_ShowsOneRelevantAction(bool followsAnyone, string title, string action, string href)
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddModerationStub();
        this.AddPostStub();
        this.AddFollowStub(new StubFollowService
        {
            GetFollowingHandler = () => Task.FromResult<IReadOnlyList<UserListItemDto>>(followsAnyone
                ? new[] { new UserListItemDto { UserId = "other-painter" } }
                : System.Array.Empty<UserListItemDto>())
        });

        var cut = Render<FollowingFeed>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Following feed");
            cut.Find(".empty-state__title").TextContent.Should().Be(title);
            var link = cut.FindAll(".empty-state a").Should().ContainSingle().Subject;
            link.TextContent.Should().Be(action);
            link.GetAttribute("href").Should().Be(href);
        });
    }
}
