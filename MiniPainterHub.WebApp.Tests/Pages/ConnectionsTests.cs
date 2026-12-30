using Bunit;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages;

public class ConnectionsTests : BunitContext
{
    [Fact]
    public void RendersFollowersAndFollowingLists()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddFollowStub(new StubFollowService
        {
            GetFollowersHandler = () => Task.FromResult<IReadOnlyList<UserListItemDto>>(new[]
            {
                new UserListItemDto
                {
                    UserId = "follower-user",
                    UserName = "follower",
                    DisplayName = "Follower Painter"
                }
            }),
            GetFollowingHandler = () => Task.FromResult<IReadOnlyList<UserListItemDto>>(new[]
            {
                new UserListItemDto
                {
                    UserId = "following-user",
                    UserName = "following",
                    DisplayName = "Following Painter"
                }
            })
        });

        var cut = Render<Connections>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Followers");
            cut.Markup.Should().Contain("Following");
            cut.Markup.Should().Contain("Follower Painter");
            cut.Markup.Should().Contain("Following Painter");
        });
    }

    [Fact]
    public void WhenOnlyOneListIsEmpty_ShowsAShortMessageWithTheOtherList()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddFollowStub(new StubFollowService
        {
            GetFollowingHandler = () => Task.FromResult<IReadOnlyList<UserListItemDto>>(new[]
            {
                new UserListItemDto { UserId = "other-painter", DisplayName = "Other Painter" }
            })
        });

        var cut = Render<Connections>();

        cut.WaitForAssertion(() =>
        {
            cut.Find(".empty-state__text").TextContent.Should().Be("No one yet.");
            cut.Find(".entity-list").TextContent.Should().Contain("Other Painter");
            cut.FindAll(".empty-state").Should().BeEmpty();
        });
    }

    [Fact]
    public void WhenConnectionsAreEmpty_OffersOneLinkToFindPainters()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddFollowStub();

        var cut = Render<Connections>();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".empty-state").Should().ContainSingle();
            cut.Find(".empty-state__title").TextContent.Should().Be("You don't follow anyone yet");
            cut.Find(".empty-state a").GetAttribute("href").Should().Be("/search");
        });
    }
}
