using Bunit;
using FluentAssertions;
using MiniPainterHub.WebApp.Shared;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Shared;

public class MeLinksTests : BunitContext
{
    [Fact]
    public void RendersSocialLinksAndUnreadBadge()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        var cut = Render<AccountLinks>(parameters => parameters
            .Add(x => x.Compact, true)
            .Add(x => x.MessageCount, 1)
            .Add(x => x.SupportCount, 3));

        cut.Find("a[href='/messages']").TextContent.Should().Contain("1");
        cut.Find("a[href='/connections']").TextContent.Should().Contain("Connections");
        cut.Find("[data-testid='support-nav-link']").TextContent.Should().Contain("3");
        cut.Find("[data-testid='sign-in-methods-nav-link']").TextContent.Should().Contain("Sign-in methods");
    }
}
