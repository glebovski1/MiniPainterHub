using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using MiniPainterHub.WebApp.Layout;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Layout;

public class NavMenuTests : BunitContext
{
    [Fact]
    public void WhenAuthenticated_RendersGlobalNavigationAndLogout()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddAuthStub();
        this.AddProfileStub();
        this.AddConversationStub();
        this.AddAdminStub();
        Services.AddSingleton(new UserPanelState());

        var cut = Render<NavMenu>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Latest");
            cut.Markup.Should().Contain("Explore");
            cut.Markup.Should().Contain("Projects");
            cut.Markup.Should().NotContain("Top posts");
            cut.Markup.Should().NotContain("Highlights");
            cut.Markup.Should().NotContain("Following");
            cut.Markup.Should().Contain("Messages");
            cut.FindAll("[data-testid='nav-login']").Should().BeEmpty();
            cut.Find("[data-testid='nav-search-link']").GetAttribute("href").Should().Be("/search");
            cut.Find("[data-testid='nav-projects']").GetAttribute("href").Should().Be("/projects");
            cut.Find("[data-testid='nav-more']").TextContent.Should().Contain("More");
            cut.FindAll("a[href='/posts/top'], a[href='/home'], a[href='/posts/all']").Should().BeEmpty();
            cut.Find("[data-testid='nav-more-about']").Should().NotBeNull();
            cut.Find("[data-testid='nav-more-privacy']").Should().NotBeNull();
            cut.Find("[data-testid='nav-more-terms']").Should().NotBeNull();
            cut.Find("[data-testid='nav-logout']").Should().NotBeNull();
        });
    }

    [Fact]
    public void WhenAnonymous_RendersGlobalNavigationAndAnonymousSessionLinks()
    {
        var auth = this.AddAuthorization();
        auth.SetNotAuthorized();
        this.AddAuthStub();
        this.AddProfileStub();
        this.AddConversationStub();
        this.AddAdminStub();
        Services.AddSingleton(new UserPanelState());

        var cut = Render<NavMenu>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Latest");
            cut.Markup.Should().Contain("Explore");
            cut.Markup.Should().Contain("Projects");
            cut.Markup.Should().NotContain("Top posts");
            cut.Markup.Should().NotContain("Highlights");
            cut.Markup.Should().NotContain("Following");
            cut.Markup.Should().NotContain("Messages");
            cut.Find("[data-testid='nav-login']").Should().NotBeNull();
            cut.Find("[data-testid='nav-search-link']").GetAttribute("href").Should().Be("/search");
            cut.Find("[data-testid='nav-toggle']").Should().NotBeNull();
            cut.Find("[data-testid='brand-mark']").GetAttribute("width").Should().Be("50");
            cut.Find("[data-testid='brand-mark']").GetAttribute("height").Should().Be("50");
            cut.FindAll("[data-testid='nav-logout']").Should().BeEmpty();
        });
    }

    [Fact]
    public void SearchPage_OnlyMarksExploreAsActive()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddAuthStub();
        this.AddProfileStub();
        this.AddConversationStub();
        this.AddAdminStub();
        Services.AddSingleton(new UserPanelState());
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        nav.NavigateTo("/search");

        var cut = Render<NavMenu>();
        var latest = cut.FindAll("a").Single(link => link.TextContent.Contains("Latest"));
        var explore = cut.FindAll("a").Single(link => link.TextContent.Contains("Explore"));

        latest.ClassList.Should().NotContain("active");
        explore.GetAttribute("href").Should().Be("/search");
        explore.ClassList.Should().Contain("active");
        cut.Find("[data-testid='nav-search-link']").ClassList.Should().NotContain("active");
    }
}
