using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages;

public class ShellPagesTests : BunitContext
{
    [Fact]
    public void About_RendersPrimaryCallsToAction()
    {
        var cut = Render<About>();

        cut.FindAll(".page-hero__eyebrow").Should().BeEmpty();
        cut.Markup.Should().Contain("Miniature painting is better when the process is shared.");
        cut.Find("header img").GetAttribute("src").Should().Be("images/painting-desk.jpg");
        cut.Markup.Should().Contain("What belongs here");
        cut.Markup.Should().Contain("Our community promise");
        cut.Markup.Should().Contain("Curiosity over gatekeeping");
        cut.Markup.Should().NotContain("Portfolio Update");
        cut.Markup.Should().NotContain("Build:");
        cut.Find("header a[href='/']").TextContent.Should().Be("See the latest posts");
        cut.FindAll("a").Select(link => link.GetAttribute("href")).Should().Contain("/posts/new");
    }

    [Theory]
    [InlineData("/posts/top")]
    [InlineData("/home")]
    [InlineData("/posts/all")]
    public void RetiredFeedRoute_ReplacesCurrentHistoryEntryWithFeed(string path)
    {
        typeof(RetiredFeedRedirect).GetCustomAttributes<RouteAttribute>()
            .Select(route => route.Template).Should().Contain(path);
        var nav = Services.GetRequiredService<BunitNavigationManager>();
        nav.NavigateTo(path);

        Render<RetiredFeedRedirect>();

        nav.Uri.Should().Be(nav.BaseUri);
        nav.History.First().Options.ReplaceHistoryEntry.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, "Join", "/register")]
    [InlineData(true, "New post", "/posts/new")]
    public void EmptyFeed_OffersOneActionForTheCurrentVisitor(bool signedIn, string text, string href)
    {
        var auth = this.AddAuthorization();
        if (signedIn)
        {
            auth.SetAuthorized("painter");
        }
        this.AddPostStub();

        var cut = Render<MiniPainterHub.WebApp.Pages.Index>();

        cut.WaitForAssertion(() =>
        {
            cut.Find(".empty-state__title").TextContent.Should().Be("No posts yet");
            var link = cut.FindAll(".empty-state a").Should().ContainSingle().Subject;
            link.TextContent.Should().Be(text);
            link.GetAttribute("href").Should().Be(href);
        });
    }

    [Fact]
    public void Index_RendersLatestPostsHeadingAndCards()
    {
        this.AddAuthorization();
        this.AddModerationStub();
        this.AddPostStub(new StubPostService
        {
            GetAllHandler = (_, _) => Task.FromResult(new MiniPainterHub.WebApp.Services.Http.ApiResult<PagedResult<PostSummaryDto>>(
                true,
                System.Net.HttpStatusCode.OK,
                new PagedResult<PostSummaryDto>
                {
                    Items = new[]
                    {
                        new PostSummaryDto
                        {
                            Id = 1,
                            Title = "Latest post",
                            Snippet = "Newest work",
                            AuthorId = "artist-1",
                            AuthorName = "Artist One",
                            CreatedAt = DateTime.UtcNow
                        }
                    },
                    PageNumber = 1,
                    PageSize = 9,
                    TotalCount = 1
                }))
        });

        var cut = Render<MiniPainterHub.WebApp.Pages.Index>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Latest posts");
            cut.Markup.Should().Contain("Latest post");
            cut.Find(".feed-heading h1").TextContent.Should().Be("Latest posts");
            cut.FindAll(".page-hero__actions").Should().BeEmpty();
        });
    }
}
