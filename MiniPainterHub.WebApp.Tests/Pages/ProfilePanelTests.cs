using Bunit;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages;

public class ProfilePanelTests : BunitContext
{
    public ProfilePanelTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void Save_WithNoBio_PreservesNameAfterParentRender()
    {
        UpdateUserProfileDto? captured = null;
        var cut = Render<ProfilePanel>(p => p.Add<UpdateUserProfileDto>(x => x.OnSave, dto => captured = dto));
        cut.Find("#painter-name").Change("A painter");
        cut.Render();
        cut.Find("form").Submit();

        captured!.DisplayName.Should().Be("A painter");
        captured.Bio.Should().BeNullOrEmpty();
    }

    [Fact]
    public void Save_WhenEditing_InvokesOnSaveWithCurrentValues()
    {
        UpdateUserProfileDto? captured = null;
        var cut = Render<ProfilePanel>(parameters => parameters
            .Add(p => p.Profile, new UserProfileDto { UserId = "user-1", DisplayName = "Old", Bio = "Old bio" })
            .Add<UpdateUserProfileDto>(p => p.OnSave, dto => captured = dto));

        cut.Find("[data-testid='profile-display-name']").Change("New Name");
        cut.Find("[data-testid='profile-bio']").Change("New bio");
        cut.Find("[data-testid='profile-save']").Click();

        captured.Should().NotBeNull();
        captured!.DisplayName.Should().Be("New Name");
        captured.Bio.Should().Be("New bio");
    }

    [Fact]
    public void RemoveAvatar_WhenNoAvatar_DisablesButton()
    {
        var cut = Render<ProfilePanel>(parameters => parameters
            .Add(p => p.Profile, new UserProfileDto { UserId = "user-1", DisplayName = "User One", AvatarUrl = null }));

        cut.Find("[data-testid='profile-avatar-remove']").HasAttribute("disabled").Should().BeTrue();
    }

}
