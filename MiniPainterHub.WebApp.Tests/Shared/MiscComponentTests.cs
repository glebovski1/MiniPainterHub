using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Shared;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Shared;

public class MiscComponentTests : BunitContext
{
    [Fact]
    public void PageHero_RendersStudioPrimitiveSlotsAndClasses()
    {
        var cut = Render<PageHero>(parameters => parameters
            .Add(component => component.Eyebrow, "Studio")
            .Add(component => component.Title, "Workbench")
            .Add(component => component.Description, "A focused workspace.")
            .Add(component => component.Actions, (RenderFragment)(builder =>
            {
                builder.AddMarkupContent(0, "<button class=\"btn btn-primary\">Create</button>");
            }))
            .Add(component => component.Metrics, (RenderFragment)(builder =>
            {
                builder.AddMarkupContent(0, "<div class=\"metric-chip\">3 posts</div>");
            })));

        cut.FindAll(".page-hero__eyebrow").Should().BeEmpty();
        cut.Find(".page-hero").Should().NotBeNull();
        cut.Find(".page-hero__header--with-actions").Should().NotBeNull();
        cut.Find(".page-hero__actions .btn").TextContent.Should().Contain("Create");
        cut.Find(".page-hero__support .metric-chip").TextContent.Should().Contain("3 posts");
    }

    [Fact]
    public void SectionHeader_RendersContentAndActionRegions()
    {
        var cut = Render<SectionHeader>(parameters => parameters
            .Add(component => component.Eyebrow, "Queue")
            .Add(component => component.Title, "Latest work")
            .Add(component => component.Description, "Fresh from the studio.")
            .Add(component => component.Actions, (RenderFragment)(builder =>
            {
                builder.AddMarkupContent(0, "<a class=\"btn btn-outline-secondary\" href=\"/posts/all\">View all</a>");
            })));

        cut.FindAll(".section-label").Should().BeEmpty();
        cut.Find(".section-heading__content").TextContent.Should().Contain("Latest work");
        cut.Find(".section-heading__actions .btn").TextContent.Should().Contain("View all");
    }

    [Fact]
    public void EmptyState_RendersConfiguredStructureAndTestId()
    {
        var cut = Render<EmptyState>(parameters => parameters
            .Add(component => component.Title, "No work yet")
            .Add(component => component.Description, "Start with a first post.")
            .Add(component => component.TestId, "empty-work"));

        cut.Find("[data-testid='empty-work']").ClassList.Should().Contain("empty-state");
        cut.FindAll(".empty-state__icon, i").Should().BeEmpty();
        cut.Find(".empty-state__title").TextContent.Should().Be("No work yet");
    }

    [Fact]
    public void TagBadgeList_WhenTagClicked_NavigatesToEncodedSearchRoute()
    {
        var cut = Render<TagBadgeList>(parameters => parameters
            .Add(component => component.Tags, new[]
            {
                new TagDto { Name = "Glazing Basics", Slug = "glazing-basics" }
            }));

        cut.Find("[data-testid='tag-link']").Click();

        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri
            .Should().Be("http://localhost/search?q=Glazing%20Basics&tab=posts&tag=glazing-basics");
    }

    [Fact]
    public void PhoneTabs_UseSignInForVisitors()
    {
        this.AddAuthorization();
        var cut = Render<MiniPainterHub.WebApp.Layout.PhoneTabs>();

        cut.FindAll("a").Should().HaveCount(5);
        cut.Find("a[href='/login']").TextContent.Should().Contain("Sign in");
        cut.FindAll("a[href='/me']").Should().BeEmpty();
    }

    [Fact]
    public void PhoneTabs_IncludeMeWhenSignedIn()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddConversationStub();
        this.AddProfileStub();
        var cut = Render<MiniPainterHub.WebApp.Layout.PhoneTabs>();

        cut.FindAll("a").Should().HaveCount(5);
        cut.Find("a[href='/me']").TextContent.Should().Contain("Me");
        cut.FindAll("a[href='/login']").Should().BeEmpty();
    }
}
