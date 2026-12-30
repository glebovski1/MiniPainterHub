using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages.Guides;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages.Guides;

public class GuideListTests : BunitContext
{
    [Theory]
    [InlineData(true, "Write a guide", "/guides/new")]
    [InlineData(false, "Sign in to write one", "/login?returnUrl=%2Fguides%2Fnew")]
    public void EmptyGuides_OfferWritingToBothVisitorsAndMembers(bool signedIn, string text, string href)
    {
        var auth = this.AddAuthorization();
        if (signedIn)
        {
            auth.SetAuthorized("painter");
        }
        this.AddGuideStub();

        var cut = Render<GuideList>();

        cut.WaitForAssertion(() =>
        {
            cut.Find(".empty-state__title").TextContent.Should().Be("No guides yet");
            var action = cut.Find(".empty-state a");
            action.TextContent.Should().Be(text);
            action.GetAttribute("href").Should().Be(href);
        });
    }

    [Theory]
    [InlineData(1, "1 step")]
    [InlineData(3, "3 steps")]
    public void WhenGuidesLoad_RendersGuideCards(int stepCount, string stepLabel)
    {
        this.AddAuthorization();
        this.AddGuideStub(new StubPaintingGuideService
        {
            GetAllHandler = (_, _) => Task.FromResult(new ApiResult<PagedResult<PaintingGuideSummaryDto>>(
                true,
                HttpStatusCode.OK,
                new PagedResult<PaintingGuideSummaryDto>
                {
                    Items = new List<PaintingGuideSummaryDto>
                    {
                        new()
                        {
                            Id = 5,
                            Title = "Red cloak guide",
                            Snippet = "Paint a red cloak.",
                            AuthorName = "Painter",
                            AuthorId = "user-1",
                            CreatedAt = DateTime.UtcNow,
                            StepCount = stepCount
                        }
                    },
                    PageNumber = 1,
                    PageSize = 12,
                    TotalCount = 1
                }))
        });

        var cut = Render<GuideList>();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[data-testid='guide-card']").Should().HaveCount(1);
            cut.Markup.Should().Contain("Red cloak guide");
            cut.Find(".guide-card__meta span").TextContent.Should().Be(stepLabel);
        });
    }
}
