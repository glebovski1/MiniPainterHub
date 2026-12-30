using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages.News;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages.News;

public class NewsListTests : BunitContext
{
    [Fact]
    public void FailedNewsLoad_TryAgainRecoversToTheFeedLink()
    {
        this.AddAuthorization();
        var failed = true;
        this.AddNewsStub(new StubNewsAnnouncementService
        {
            GetAllHandler = (_, _) => Task.FromResult(failed
                ? new ApiResult<PagedResult<NewsAnnouncementSummaryDto>>(false, HttpStatusCode.ServiceUnavailable, null)
                : new ApiResult<PagedResult<NewsAnnouncementSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<NewsAnnouncementSummaryDto>()))
        });

        var cut = Render<NewsList>();
        var error = cut.WaitForElement("[data-testid='news-error']");
        error.TextContent.Should().Contain("News didn't load").And.NotContain("503");

        failed = false;
        cut.Find("button").Click();
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[role='alert']").Should().BeEmpty();
            cut.Find(".empty-state__title").TextContent.Should().Be("No news yet");
            cut.Find(".empty-state__text").TextContent.Should().Contain("Roll & Paint");
            cut.Find(".empty-state a").GetAttribute("href").Should().Be("/");
        });
    }

    [Fact]
    public void WhenAnnouncementsLoad_RendersNewsCards()
    {
        this.AddAuthorization();
        this.AddNewsStub(new StubNewsAnnouncementService
        {
            GetAllHandler = (_, _) => Task.FromResult(new ApiResult<PagedResult<NewsAnnouncementSummaryDto>>(
                true,
                HttpStatusCode.OK,
                new PagedResult<NewsAnnouncementSummaryDto>
                {
                    Items = new List<NewsAnnouncementSummaryDto>
                    {
                        new()
                        {
                            Id = 3,
                            Title = "Challenge week",
                            Summary = "A new painting prompt is live.",
                            AuthorName = "Admin",
                            AuthorId = "admin",
                            PublishedAt = DateTime.UtcNow
                        }
                    },
                    PageNumber = 1,
                    PageSize = 10,
                    TotalCount = 1
                }))
        });

        var cut = Render<NewsList>();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[data-testid='news-card']").Should().HaveCount(1);
            cut.Markup.Should().Contain("Challenge week");
            cut.Markup.Should().Contain("A new painting prompt is live.");
        });
    }
}
