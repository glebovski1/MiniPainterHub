using System.Threading.Tasks;
using Bunit;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Shared;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Shared;

public class ReportActionTests : BunitContext
{
    public ReportActionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./Shared/ActionDialog.razor.js").Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Submit_WithOtherReasonAndNoDetails_ShowsValidationError()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        var called = false;
        this.AddReportStub(new StubReportService
        {
            ReportPostHandler = (_, _) =>
            {
                called = true;
                return Task.FromResult(true);
            }
        });

        var cut = Render<ReportAction>(parameters => parameters
            .Add(p => p.TargetType, ReportTargetTypes.Post)
            .Add(p => p.TargetId, "12")
            .Add(p => p.OwnerUserId, "author-user")
            .Add(p => p.TestIdPrefix, "report"));

        cut.Find("[data-testid='report-toggle']").Click();
        cut.Find("[data-testid='report-reason']").Change(ReportReasonCodes.Other);
        cut.Find("[data-testid='report-submit']").Click();

        cut.WaitForAssertion(() =>
        {
            called.Should().BeFalse();
            cut.Find("[data-testid='report-error']").TextContent.Should().Contain("Tell us what happened");
        });
    }

    [Fact]
    public void Submit_WhenAuthenticatedAndNotOwner_CallsReportServiceAndShowsSuccess()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        int? capturedPostId = null;
        CreateReportRequestDto? capturedRequest = null;
        this.AddReportStub(new StubReportService
        {
            ReportPostHandler = (postId, request) =>
            {
                capturedPostId = postId;
                capturedRequest = request;
                return Task.FromResult(true);
            }
        });

        var cut = Render<ReportAction>(parameters => parameters
            .Add(p => p.TargetType, ReportTargetTypes.Post)
            .Add(p => p.TargetId, "42")
            .Add(p => p.OwnerUserId, "author-user")
            .Add(p => p.TestIdPrefix, "report"));

        cut.Find("[data-testid='report-toggle']").Click();
        cut.Find("[data-testid='report-submit']").Click();

        cut.WaitForAssertion(() =>
        {
            capturedPostId.Should().Be(42);
            capturedRequest.Should().NotBeNull();
            capturedRequest!.ReasonCode.Should().Be(ReportReasonCodes.Spam);
            cut.Find("[data-testid='report-result']").TextContent.Should().Contain("Thank you");
        });
    }

    [Fact]
    public void Submit_WhenServiceThrows_ShowsRecoverableError()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        this.AddReportStub(new StubReportService
        {
            ReportPostHandler = (_, _) => throw new System.InvalidOperationException("boom")
        });

        var cut = Render<ReportAction>(parameters => parameters
            .Add(p => p.TargetType, ReportTargetTypes.Post)
            .Add(p => p.TargetId, "42")
            .Add(p => p.OwnerUserId, "author-user")
            .Add(p => p.TestIdPrefix, "report"));

        cut.Find("[data-testid='report-toggle']").Click();
        cut.Find("[data-testid='report-submit']").Click();

        cut.WaitForAssertion(() =>
            cut.Find("[data-testid='report-error']").TextContent.ToLowerInvariant().Should().Contain("couldn't submit the report"));
    }

    [Fact]
    public void Submit_ProjectReport_UsesProjectEndpoint()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        int? capturedProjectId = null;
        this.AddReportStub(new StubReportService
        {
            ReportProjectHandler = (projectId, _) =>
            {
                capturedProjectId = projectId;
                return Task.FromResult(true);
            }
        });

        var cut = Render<ReportAction>(parameters => parameters
            .Add(p => p.TargetType, ReportTargetTypes.HobbyProject)
            .Add(p => p.TargetId, "73")
            .Add(p => p.OwnerUserId, "author-user")
            .Add(p => p.TestIdPrefix, "project-report"));

        cut.Find("[data-testid='project-report-toggle']").Click();
        cut.Find("[data-testid='project-report-submit']").Click();

        cut.WaitForAssertion(() => capturedProjectId.Should().Be(73));
    }
}
