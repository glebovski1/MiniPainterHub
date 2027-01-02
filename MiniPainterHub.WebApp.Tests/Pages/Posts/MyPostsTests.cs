using System.Security.Claims;
using System.Net;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages.Posts;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages.Posts;

public class MyPostsTests : BunitContext
{
    [Fact]
    public void WhenAuthenticatedAndProfileIsMissing_DoesNotRedirectToLogin()
    {
        var auth = this.AddAuthorization();
        auth.SetAuthorized("claims-user");
        auth.SetClaims(new Claim(ClaimTypes.NameIdentifier, "user-1"));
        this.AddProfileStub(new StubProfileService
        {
            GetMineHandler = () => Task.FromResult<UserProfileDto?>(null)
        });
        this.AddPostStub(new StubPostService
        {
            GetAllHandler = (_, _) => Task.FromResult(
                new ApiResult<PagedResult<PostSummaryDto>>(
                    true,
                    HttpStatusCode.OK,
                    new PagedResult<PostSummaryDto>
                    {
                        Items = new List<PostSummaryDto>(),
                        PageNumber = 1,
                        PageSize = 9,
                        TotalCount = 0
                    }))
        });

        var cut = Render<MyPosts>();

        cut.WaitForAssertion(() =>
        {
            this.CurrentPath().Should().NotBe("/login");
            cut.Find("h1").TextContent.Should().Be("My posts");
            cut.Find(".empty-state__title").TextContent.Should().Be("Nothing shared yet");
            cut.Find(".empty-state a").GetAttribute("href").Should().Be("/posts/new");
        });
    }

    [Fact]
    public void WhenUnauthenticated_RedirectsToLogin()
    {
        var auth = this.AddAuthorization();
        auth.SetNotAuthorized();
        this.AddProfileStub();
        this.AddPostStub();

        var cut = Render<MyPosts>();

        cut.WaitForAssertion(() =>
        {
            this.CurrentPath().Should().Be("/login");
        });
    }
}
