using System;
using System.Collections.Generic;
using System.Linq;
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

public class SearchTests : BunitContext
{
    [Fact]
    public void AllTab_RendersOverviewResults()
    {
        this.AddAuthorization();
        this.AddModerationStub();
        this.AddSearchStub(new StubSearchService
        {
            GetOverviewHandler = _ => Task.FromResult(new MiniPainterHub.WebApp.Services.Http.ApiResult<SearchOverviewDto?>(true, System.Net.HttpStatusCode.OK, new SearchOverviewDto
            {
                Posts =
                {
                    new PostSummaryDto
                    {
                        Id = 10,
                        Title = "Non-metallic metal",
                        Snippet = "NMM guide",
                        AuthorId = "user-1",
                        AuthorName = "Painter",
                        CreatedAt = DateTime.UtcNow
                    }
                },
                Projects =
                {
                    new HobbyProjectSummaryDto
                    {
                        Id = 44,
                        OwnerUserId = "user-1",
                        OwnerUserName = "painter",
                        OwnerDisplayName = "Painter Prime",
                        Title = "Stormcast army diary",
                        Description = "A growing gold and blue force.",
                        Kind = HobbyProjectKinds.Army,
                        Status = HobbyProjectStatuses.InProgress,
                        EntryCount = 4,
                        IsPublic = true,
                        UpdatedUtc = DateTime.UtcNow
                    }
                },
                Users =
                {
                    new UserListItemDto
                    {
                        UserId = "user-1",
                        UserName = "painter",
                        DisplayName = "Painter Prime"
                    }
                },
                Tags =
                {
                    new SearchTagResultDto
                    {
                        Name = "nmm",
                        Slug = "nmm",
                        PostCount = 3
                    }
                }
            }))
        });

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/search?q=nmm");

        var cut = Render<Search>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Find hobby projects, painters, paint recipes, techniques, and finished miniatures.");
            cut.Find(".page-hero").ClassList.Should().Contain("page-hero--compact");
            cut.Find("[data-testid='search-overview-results']").TextContent.Should().Contain("Non-metallic metal");
            cut.Find("[data-testid='search-overview-projects']").TextContent.Should().Contain("Stormcast army diary");
            cut.Find("[data-testid='search-overview-users']").TextContent.Should().Contain("Painter Prime");
            cut.Find("[data-testid='search-overview-tags']").TextContent.Should().Contain("#nmm");
        });
    }

    [Fact]
    public void ProjectsTab_RendersDedicatedProjectResults()
    {
        this.AddAuthorization();
        this.AddModerationStub();
        this.AddSearchStub(new StubSearchService
        {
            SearchProjectsHandler = (_, page, pageSize) => Task.FromResult(
                new MiniPainterHub.WebApp.Services.Http.ApiResult<PagedResult<HobbyProjectSummaryDto>?>(true, System.Net.HttpStatusCode.OK, new PagedResult<HobbyProjectSummaryDto>
                {
                    Items = new[]
                    {
                        new HobbyProjectSummaryDto
                        {
                            Id = 91,
                            OwnerUserId = "painter-1",
                            OwnerUserName = "painter",
                            OwnerDisplayName = "Painter",
                            Title = "Desert warband",
                            Description = "Weathered skirmish force.",
                            Kind = HobbyProjectKinds.Warband,
                            Status = HobbyProjectStatuses.Completed,
                            EntryCount = 6,
                            ShowcaseCount = 3,
                            IsPublic = true,
                            UpdatedUtc = DateTime.UtcNow
                        }
                    },
                    PageNumber = page,
                    PageSize = pageSize,
                    TotalCount = 1
                }))
        });

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/search?q=desert&tab=projects");

        var cut = Render<Search>();

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='search-projects-results']").TextContent.Should().Contain("Desert warband");
            cut.Find("[data-testid='search-tab-projects']").ClassList.Should().Contain("active");
        });
    }

    [Fact]
    public void TagResult_ClickNavigatesToPostsTabWithTagFilter()
    {
        this.AddAuthorization();
        this.AddModerationStub();
        this.AddSearchStub(new StubSearchService
        {
            SearchTagsHandler = (_, page, pageSize) => Task.FromResult(new MiniPainterHub.WebApp.Services.Http.ApiResult<PagedResult<SearchTagResultDto>?>(true, System.Net.HttpStatusCode.OK, new PagedResult<SearchTagResultDto>
            {
                Items = new[]
                {
                    new SearchTagResultDto
                    {
                        Name = "glazing",
                        Slug = "glazing",
                        PostCount = 2
                    }
                },
                PageNumber = page,
                PageSize = pageSize,
                TotalCount = 1
            }))
        });

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/search?q=gl&tab=tags");

        var cut = Render<Search>();

        cut.WaitForElement("[data-testid='search-tag-result']");
        cut.Find("[data-testid='search-tag-result']").Click();

        nav.Uri.Should().Contain("/search?");
        nav.Uri.Should().Contain("tab=posts");
        nav.Uri.Should().Contain("tag=glazing");
        nav.Uri.Should().Contain("q=glazing");
    }

    [Theory]
    [InlineData("all")]
    [InlineData("posts")]
    [InlineData("projects")]
    [InlineData("users")]
    [InlineData("tags")]
    public void NoResults_OffersOneClearActionWithTheActualQuery(string tab)
    {
        this.AddAuthorization();
        this.AddSearchStub();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/search?q=blue%20primer&tab={tab}");

        var cut = Render<Search>();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".empty-state").Should().ContainSingle();
            cut.Find(".empty-state__title").TextContent.Should().Be("Nothing matches \"blue primer\"");
            cut.Find(".empty-state a").GetAttribute("href").Should().Be("/search");
        });
    }

    [Fact]
    public void FailedSearch_RendersOneFocusTargetAlert()
    {
        this.AddAuthorization();
        this.AddModerationStub();
        this.AddSearchStub(new StubSearchService
        {
            GetOverviewHandler = _ => Task.FromResult(
                new MiniPainterHub.WebApp.Services.Http.ApiResult<SearchOverviewDto?>(false, System.Net.HttpStatusCode.ServiceUnavailable, null))
        });
        JSInterop.Mode = JSRuntimeMode.Loose;

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/search?q=weathering");

        var cut = Render<Search>();

        cut.WaitForAssertion(() =>
        {
            var alerts = cut.FindAll("[role='alert']");
            alerts.Should().ContainSingle();
            alerts[0].GetAttribute("tabindex").Should().Be("-1");
            alerts[0].TextContent.Should().Contain("Search results didn't load");
            alerts[0].TextContent.Should().Contain("The connection may have dropped.");
            cut.Find("[data-testid='search-error'] button").TextContent.Should().Be("Try again");
            JSInterop.Invocations.Should().NotBeEmpty();
        });
    }
}
