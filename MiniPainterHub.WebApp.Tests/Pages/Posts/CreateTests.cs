using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Bunit;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages.Posts;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages.Posts;

public class CreateTests : BunitContext
{
    private const string DraftStorageKey = "minipainterhub.createPostDraft.v2.user-1";

    [Fact]
    public void Draft_DoesNotAdoptLegacyOrAnotherAuthorsPost()
    {
        var js = AddComposerStubs();
        const string other = "minipainterhub.createPostDraft.v2.other";
        const string legacy = "minipainterhub.createPostDraft.v1";
        js.LocalStorage[legacy] = js.LocalStorage[other] = """{"title":"Private post"}""";
        var cut = Render<Create>();
        cut.Find("[data-testid='create-post-title']").GetAttribute("value").Should().BeNullOrEmpty();
        cut.Find("[data-testid='create-post-title']").Change("My own post");
        js.Invocations.Should().NotContain(call => call.Identifier == "localStorage.getItem" && call.Arguments.Contains(legacy));
        js.LocalStorage[other].Should().Contain("Private post");
        js.LocalStorage[DraftStorageKey].Should().Contain("My own post");
    }

    private sealed class PendingAccount : AuthenticationStateProvider
    {
        public TaskCompletionSource<AuthenticationState> State { get; } = new();
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => State.Task;
    }

    [Fact]
    public void Draft_WaitsForTheOriginalAccountBeforeRestoring()
    {
        var js = AddComposerStubs();
        js.LocalStorage[DraftStorageKey] = """{"title":"Delayed account"}""";
        var auth = new PendingAccount();
        Services.AddSingleton<AuthenticationStateProvider>(auth);
        var cut = Render<Create>();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.Uri.Should().NotEndWith("/login");
        cut.FindAll("[data-testid='create-post-draft-restored']").Should().BeEmpty();
        auth.State.SetResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "user-1") }, "test"))));
        cut.WaitForAssertion(() =>
            cut.Find("[data-testid='create-post-title']").GetAttribute("value").Should().Be("Delayed account"));
    }

    [Fact]
    public void RendersCreatePostFormWithStableSelectors()
    {
        AddComposerStubs();

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-form']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-title']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-content']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-recipe-fields']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-miniature']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-paints-used']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-techniques']").Should().NotBeNull();
        cut.Find("[data-testid='create-post-upload-zone']").Should().NotBeNull();
        foreach (var fold in cut.FindAll(".composer-toggle"))
        {
            fold.GetAttribute("aria-expanded").Should().Be("false");
        }
        cut.FindAll(".composer-fold[hidden]").Should().HaveCount(3);
        cut.Markup.Should().Contain("Start with a photo of the piece");
        cut.Find("[data-testid='create-post-submit']").Should().NotBeNull();
    }

    [Fact]
    public async Task Submit_WhenDraftStorageIsBlocked_StillPublishes()
    {
        this.SetAuthenticatedUser("user-1", "painter");
        Services.AddSingleton<IJSRuntime>(new RecordingJsRuntime { BlockDraftStorage = true });
        this.AddSearchStub();
        this.AddPostStub(new StubPostService
        {
            CreateHandler = _ => Task.FromResult(new PostDto { Id = 321 })
        });
        var cut = Render<Create>();
        cut.Find("[data-testid='create-post-title']").Change("A new title");
        cut.Find("[data-testid='create-post-content']").Change("Another layer of paint");
        await cut.Find("[data-testid='create-post-form']").SubmitAsync();
        Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/posts/321");
    }

    [Fact]
    public async Task Submit_WithoutImages_CreatesPostNavigatesAndClearsDraft()
    {
        CreatePostDto? captured = null;
        var js = AddComposerStubs(new StubPostService
        {
            CreateHandler = dto =>
            {
                captured = dto;
                return Task.FromResult(new PostDto
                {
                    Id = 123,
                    Title = dto.Title,
                    Content = dto.Content,
                    CreatedById = "user-1"
                });
            }
        });

        var cut = Render<Create>();
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find("[data-testid='create-post-title']").Change("New title");
        cut.Find("[data-testid='create-post-content']").Change("New content");
        js.LocalStorage.Should().ContainKey(DraftStorageKey);

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            nav.Uri.Should().Be("http://localhost/posts/123");
            captured.Should().NotBeNull();
            captured!.Title.Should().Be("New title");
            captured.Content.Should().Be("New content");
            js.LocalStorage.Should().NotContainKey(DraftStorageKey);
        });
    }

    [Fact]
    public async Task Submit_WithTags_ShowsDistinctChipsAndSendsThemToTheApi()
    {
        CreatePostDto? captured = null;
        AddComposerStubs(new StubPostService
        {
            CreateHandler = dto =>
            {
                captured = dto;
                return Task.FromResult(new PostDto
                {
                    Id = 124,
                    Title = dto.Title,
                    Content = dto.Content,
                    CreatedById = "user-1"
                });
            }
        });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-title']").Change("Tagged title");
        cut.Find("[data-testid='create-post-content']").Change("Tagged content");
        cut.Find("[data-testid='create-post-tags']").Input("glazing, NMM, glazing");

        cut.WaitForAssertion(() =>
            cut.FindAll("[data-testid='create-post-tag-chip']").Should().HaveCount(2));

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            captured.Should().NotBeNull();
            captured!.Tags.Should().Equal("glazing", "NMM");
        });
    }

    [Fact]
    public async Task Submit_WithRecipeFields_SendsThemToTheApiAndSummarizesPaints()
    {
        CreatePostDto? captured = null;
        AddComposerStubs(new StubPostService
        {
            CreateHandler = dto =>
            {
                captured = dto;
                return Task.FromResult(new PostDto
                {
                    Id = 126,
                    Title = dto.Title,
                    Content = dto.Content,
                    CreatedById = "user-1",
                    MiniatureName = dto.MiniatureName,
                    PaintsUsed = dto.PaintsUsed,
                    Techniques = dto.Techniques,
                    Difficulty = dto.Difficulty,
                    TimeSpent = dto.TimeSpent
                });
            }
        });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-recipe-toggle']").Click();
        cut.Find("[data-testid='create-post-title']").Change("Recipe title");
        cut.Find("[data-testid='create-post-content']").Change("Recipe content");
        cut.Find("[data-testid='create-post-miniature']").Change("Stormcast Liberator");
        cut.Find("[data-testid='create-post-paints-used']").Change("Retributor Armour, Reikland Fleshshade");
        cut.Find("[data-testid='create-post-techniques']").Change("Layering and glazing");
        cut.Find("[data-testid='create-post-difficulty']").Change("Intermediate");
        cut.Find("[data-testid='create-post-time-spent']").Change("4 hours");

        cut.Find("[data-testid='create-post-recipe-toggle']").Click();
        cut.Find("[data-testid='create-post-recipe-toggle']").TextContent.Should().Contain("Retributor Armour");

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            captured.Should().NotBeNull();
            captured!.MiniatureName.Should().Be("Stormcast Liberator");
            captured.PaintsUsed.Should().Be("Retributor Armour, Reikland Fleshshade");
            captured.Techniques.Should().Be("Layering and glazing");
            captured.Difficulty.Should().Be("Intermediate");
            captured.TimeSpent.Should().Be("4 hours");
        });
    }

    [Fact]
    public void Draft_RestoresTextAndTagsAndCanBeDiscarded()
    {
        var js = AddComposerStubs();
        js.LocalStorage[DraftStorageKey] = JsonSerializer.Serialize(new
        {
            title = "Draft title",
            content = "Draft body",
            miniatureName = "Test miniature",
            feedbackQuestion = "Does the light read?",
            inspiredBy = "The sky",
            tags = "glazing, nmm"
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var cut = Render<Create>();

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='create-post-draft-restored']").TextContent.Should().Contain("We kept your draft");
            cut.Find("[data-testid='create-post-title']").GetAttribute("value").Should().Be("Draft title");
            cut.Find("#post-question").GetAttribute("value").Should().Be("Does the light read?");
            cut.Find("#post-inspiration").GetAttribute("value").Should().Be("The sky");
            cut.FindAll("[data-testid='create-post-tag-chip']").Select(chip => chip.TextContent.Trim())
                .Should().Equal("#glazing", "#nmm");
        });

        cut.Find("[data-testid='create-post-discard-draft']").Click();

        cut.WaitForAssertion(() =>
        {
            js.LocalStorage.Should().NotContainKey(DraftStorageKey);
            cut.Find("[data-testid='create-post-title']").GetAttribute("value").Should().BeNullOrEmpty();
            cut.Find("[data-testid='create-post-tags']").GetAttribute("value").Should().BeNullOrEmpty();
        });
    }

    [Fact]
    public void Draft_SavesTextAndTagsButDoesNotPersistFiles()
    {
        var js = AddComposerStubs();
        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-title']").Change("Autosaved title");
        cut.Find("[data-testid='create-post-tags']").Input("weathering");
        cut.FindComponent<InputFile>().UploadFiles(CreateImage("cover.png", "image/png"));

        cut.WaitForAssertion(() =>
        {
            js.LocalStorage.Should().ContainKey(DraftStorageKey);
            var json = js.LocalStorage[DraftStorageKey];
            json.Should().Contain("Autosaved title");
            json.Should().Contain("weathering");
            json.Should().NotContain("cover.png");
        });
    }

    [Fact]
    public void Tags_ShowSuggestionsAndInsertSelectedSuggestion()
    {
        AddComposerStubs(searchStub: new StubSearchService
        {
            SearchTagsHandler = (query, page, pageSize) =>
                Task.FromResult(new ApiResult<PagedResult<SearchTagResultDto>?>(true, HttpStatusCode.OK, new PagedResult<SearchTagResultDto>
                {
                    Items = new[]
                    {
                        new SearchTagResultDto { Name = "glazing", Slug = "glazing", PostCount = 12 },
                        new SearchTagResultDto { Name = "glow-effects", Slug = "glow-effects", PostCount = 4 }
                    },
                    PageNumber = page,
                    PageSize = pageSize,
                    TotalCount = 2
                }))
        });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-tags']").Input("gl");

        cut.WaitForAssertion(() =>
            cut.FindAll("[data-testid='create-post-tag-suggestion']").Should().HaveCount(2));

        cut.FindAll("[data-testid='create-post-tag-suggestion']")[0].Click();

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='create-post-tags']").GetAttribute("value").Should().BeNullOrEmpty();
            cut.Find("[data-testid='create-post-tag-chip']").TextContent.Should().Contain("#glazing");
        });
    }

    [Fact]
    public async Task Tags_WhenSuggestionSearchFails_StillAllowsManualTagSubmit()
    {
        CreatePostDto? captured = null;
        AddComposerStubs(
            postStub: new StubPostService
            {
                CreateHandler = dto =>
                {
                    captured = dto;
                    return Task.FromResult(new PostDto { Id = 127, Title = dto.Title, Content = dto.Content, CreatedById = "user-1" });
                }
            },
            searchStub: new StubSearchService
            {
                SearchTagsHandler = (_, _, _) =>
                    Task.FromResult(new ApiResult<PagedResult<SearchTagResultDto>?>(false, HttpStatusCode.InternalServerError, null))
            });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-title']").Change("Manual tag title");
        cut.Find("[data-testid='create-post-content']").Change("Manual tag content");
        cut.Find("[data-testid='create-post-tags']").Input("zz");

        cut.WaitForAssertion(() =>
            cut.Find("[data-testid='create-post-tag-suggestion-message']").TextContent.Should().Contain("Suggestions are unavailable"));

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            captured.Should().NotBeNull();
            captured!.Tags.Should().Equal("zz");
        });
    }

    [Fact]
    public void UploadValidation_BlocksUnsupportedOversizedAndExtraImages()
    {
        AddComposerStubs();
        var cut = Render<Create>();
        var files = Enumerable.Range(1, PostImageUploadRules.MaxImagesPerPost - 2)
            .Select(index => CreateImage($"valid-{index}.png", "image/png"))
            .Append(InputFileContent.CreateFromBinary(new byte[1], "bad.gif", null, "image/gif"))
            .Append(InputFileContent.CreateFromBinary(new byte[PostImageUploadRules.MaxUploadBytes + 1], "large.jpg", null, "image/jpeg"))
            .Append(CreateImage("extra.png", "image/png"))
            .ToArray();

        cut.FindComponent<InputFile>().UploadFiles(files);

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[data-testid='create-post-image-card']").Should().HaveCount(PostImageUploadRules.MaxImagesPerPost + 1);
            cut.FindAll("[data-testid='create-post-upload-warning']").Should().HaveCount(3);
            cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeTrue();
            cut.Markup.Should().Contain("Remove extra.png");
            cut.Markup.Should().Contain("Use JPEG, PNG or WEBP");
            cut.Markup.Should().Contain("The limit is 20 MB.");
        });
    }

    [Fact]
    public void UploadValidation_RemovingInvalidImageAllowsSubmit()
    {
        AddComposerStubs();
        var cut = Render<Create>();

        cut.FindComponent<InputFile>().UploadFiles(
            CreateImage("valid.png", "image/png"),
            InputFileContent.CreateFromBinary(new byte[1], "bad.gif", null, "image/gif"));

        cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeTrue();

        cut.FindAll("[data-testid='create-post-image-remove']")[1].Click();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[data-testid='create-post-image-card']").Should().ContainSingle();
            cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeFalse();
        });
    }

    [Fact]
    public async Task PhotoPreviews_RevokeOnlyRemovedReplacedOrDisposedUrls()
    {
        this.AddPostStub(new StubPostService());
        this.AddSearchStub(new StubSearchService());
        this.SetAuthenticatedUser("user-1", "painter");
        JSInterop.Mode = JSRuntimeMode.Loose;
        var previews = JSInterop.Setup<string?[]>("domHelpers.createPhotoPreviews", _ => true);
        previews.SetResult(["blob:first", "blob:second"]);
        var cut = Render<Create>();
        cut.FindComponent<InputFile>().UploadFiles(CreateImage("one.png", "image/png"), CreateImage("two.png", "image/png"));
        cut.Find("[data-testid='create-post-image-move-down']").Click();
        cut.Find("[data-testid='create-post-image-preview']").GetAttribute("src").Should().Be("blob:second");
        cut.Find("[data-testid='create-post-photo-stage'] img").GetAttribute("src").Should().Be("blob:first");
        JSInterop.Invocations.Should().NotContain(call => call.Identifier == "URL.revokeObjectURL");

        cut.Find("[data-testid='create-post-image-remove']").Click();
        cut.Find("[data-testid='create-post-photo-stage'] img").GetAttribute("src").Should().Be("blob:second");
        previews.SetResult(["blob:replacement"]);
        cut.FindComponent<InputFile>().UploadFiles(CreateImage("new.webp", "image/webp"));
        cut.FindAll("[data-testid='create-post-image-card']").Should().HaveCount(2);
        await cut.InvokeAsync(async () => await cut.FindComponent<ComposerPhotos>().Instance.DisposeAsync());
        JSInterop.Invocations.Where(call => call.Identifier == "URL.revokeObjectURL")
            .Select(call => call.Arguments[0]).Should().Equal("blob:first", "blob:second", "blob:replacement");
    }

    [Fact]
    public async Task Submit_WithImages_UsesDisplayedOrderAndClearsDraft()
    {
        var imageNames = new List<string>();
        var tagValues = new List<string>();
        var js = AddComposerStubs(new StubPostService
        {
            CreateWithImageHandler = async content =>
            {
                foreach (var part in content)
                {
                    var disposition = part.Headers.ContentDisposition;
                    var name = disposition?.Name?.Trim('"');
                    if (name == "images")
                    {
                        imageNames.Add(disposition?.FileName?.Trim('"') ?? string.Empty);
                    }
                    else if (name == "tags")
                    {
                        tagValues.Add(await part.ReadAsStringAsync());
                    }
                }

                return new PostDto { Id = 128, Title = "Uploaded", Content = "Uploaded content", CreatedById = "user-1" };
            }
        });

        var cut = Render<Create>();
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find("[data-testid='create-post-title']").Change("Image title");
        cut.Find("[data-testid='create-post-content']").Change("Image content");
        cut.Find("[data-testid='create-post-tags']").Input("glazing");
        cut.FindComponent<InputFile>().UploadFiles(
            CreateImage("first.png", "image/png"),
            CreateImage("second.webp", "image/webp"));

        cut.FindAll("[data-testid='create-post-image-move-down']")[0].Click();
        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            nav.Uri.Should().Be("http://localhost/posts/128");
            imageNames.Should().Equal("second.webp", "first.png");
            tagValues.Should().Equal("glazing");
            js.LocalStorage.Should().NotContainKey(DraftStorageKey);
        });
    }

    [Fact]
    public async Task Submit_WhenServiceThrows_ShowsErrorMessageAndKeepsDraft()
    {
        var js = AddComposerStubs(new StubPostService
        {
            CreateHandler = _ => Task.FromException<PostDto>(new InvalidOperationException("Create failed"))
        });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-title']").Change("New title");
        cut.Find("[data-testid='create-post-content']").Change("New content");
        await cut.Find("[data-testid='create-post-form']").SubmitAsync();

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='create-post-error']").TextContent.Should().Contain("Create failed");
            js.LocalStorage.Should().ContainKey(DraftStorageKey);
        });
    }

    [Fact]
    public async Task Submit_WhileRequestIsInFlight_DisablesFormAndPreventsDuplicateCreateCalls()
    {
        var submitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSubmit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var createCalls = 0;

        AddComposerStubs(new StubPostService
        {
            CreateHandler = async dto =>
            {
                createCalls++;
                submitStarted.TrySetResult();
                await releaseSubmit.Task;
                return new PostDto
                {
                    Id = 125,
                    Title = dto.Title,
                    Content = dto.Content,
                    CreatedById = "user-1"
                };
            }
        });

        var cut = Render<Create>();

        cut.Find("[data-testid='create-post-title']").Change("New title");
        cut.Find("[data-testid='create-post-content']").Change("New content");

        var firstSubmit = cut.Find("[data-testid='create-post-form']").SubmitAsync();
        await submitStarted.Task;

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeTrue();
            cut.Find("[data-testid='create-post-submit']").TextContent.Should().Contain("Publishing…");
            cut.Find("[data-testid='create-post-cancel']").HasAttribute("disabled").Should().BeTrue();
        });

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();
        createCalls.Should().Be(1);

        releaseSubmit.TrySetResult();
        await firstSubmit;
    }

    [Fact]
    public void CancelButton_NavigatesToHome()
    {
        AddComposerStubs();
        var cut = Render<Create>();
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find("[data-testid='create-post-cancel']").Click();

        nav.Uri.Should().Be("http://localhost/");
    }

    [Fact]
    public async Task RequestedProject_WhenUnavailable_BlocksPublishUntilExplicitStandaloneChoice()
    {
        CreatePostDto? captured = null;
        this.AddHobbyProjectStub(new StubHobbyProjectService
        {
            GetMineHandler = query => Task.FromResult(ProjectPage(new[] { ProjectSummary(7, "Available project") }, query))
        });
        AddComposerStubs(new StubPostService
        {
            CreateHandler = request =>
            {
                captured = request;
                return Task.FromResult(new PostDto { Id = 201, Title = request.Title, Content = request.Content, CreatedById = "user-1" });
            }
        });
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/posts/new?projectId=999");

        var cut = Render<Create>();
        cut.WaitForElement("[data-testid='create-post-without-project']");
        cut.Find("[data-testid='create-post-project-message']").TextContent.Should().Contain("That project can't take updates");
        cut.Find("[data-testid='create-post-project']").GetAttribute("value").Should().BeNullOrEmpty();
        cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeTrue();

        cut.Find("[data-testid='create-post-title']").Change("Standalone update");
        cut.Find("[data-testid='create-post-content']").Change("Published only after an explicit standalone choice.");
        cut.Find("[data-testid='create-post-without-project']").Click();

        cut.WaitForAssertion(() =>
        {
            cut.FindAll("[data-testid='create-post-without-project']").Should().BeEmpty();
            cut.Find("[data-testid='create-post-submit']").HasAttribute("disabled").Should().BeFalse();
        });

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();
        cut.WaitForAssertion(() =>
        {
            captured.Should().NotBeNull();
            captured!.ProjectId.Should().BeNull();
            captured.MilestoneLabel.Should().BeNull();
            nav.Uri.Should().Be("http://localhost/posts/201");
        });
    }

    [Fact]
    public async Task RequestedProject_PersistsProjectAndMilestoneAndReturnsToDiaryAnchor()
    {
        CreatePostDto? captured = null;
        this.AddHobbyProjectStub(new StubHobbyProjectService
        {
            GetMineHandler = query => Task.FromResult(ProjectPage(new[] { ProjectSummary(7, "Winter army") }, query))
        });
        var js = AddComposerStubs(new StubPostService
        {
            CreateHandler = request =>
            {
                captured = request;
                return Task.FromResult(new PostDto { Id = 202, Title = request.Title, Content = request.Content, CreatedById = "user-1" });
            }
        });
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/posts/new?projectId=7");

        var cut = Render<Create>();
        cut.WaitForElement("[data-testid='create-post-milestone']");
        cut.Find("[data-testid='create-post-project']").GetAttribute("value").Should().Be("7");
        cut.Find("[data-testid='create-post-project-message']").TextContent.Should().Contain("Winter army");

        cut.Find("[data-testid='create-post-title']").Change("First squad complete");
        cut.Find("[data-testid='create-post-content']").Change("The first finished unit for the winter force.");
        cut.Find("[data-testid='create-post-milestone']").Change("First squad finished");

        cut.WaitForAssertion(() =>
        {
            js.LocalStorage[DraftStorageKey].Should().Contain("\"projectId\":7");
            js.LocalStorage[DraftStorageKey].Should().Contain("\"milestoneLabel\":\"First squad finished\"");
        });

        await cut.Find("[data-testid='create-post-form']").SubmitAsync();
        cut.WaitForAssertion(() =>
        {
            captured.Should().NotBeNull();
            captured!.ProjectId.Should().Be(7);
            captured.MilestoneLabel.Should().Be("First squad finished");
            nav.Uri.Should().Be("http://localhost/projects/7?view=diary#post-202");
            js.LocalStorage.Should().NotContainKey(DraftStorageKey);
        });
    }

    [Fact]
    public async Task EmptySubmit_ShowsFieldMessagesOnlyAfterPublishingAndFocusesTitle()
    {
        var js = AddComposerStubs();
        var cut = Render<Create>();
        cut.FindAll(".validation-message").Should().BeEmpty();
        await cut.Find("[data-testid='create-post-form']").SubmitAsync();
        cut.Find("#title-error").TextContent.Should().Contain("Give the post a title.");
        cut.Find("#story-error").TextContent.Should().Contain("Add a sentence about what you did.");
        js.Invocations.Should().Contain(call => call.Identifier == "Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public async Task Tags_EnterCommitsNewTagWithoutPublishingAndChipsCanBeRemoved()
    {
        AddComposerStubs();
        var cut = Render<Create>();
        cut.Find("[data-testid='create-post-tags-toggle']").Click();
        await cut.Find("#post-tags").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "copper" });
        cut.Find("#post-tags").KeyDown("Enter");
        cut.Find("[data-testid='create-post-tag-chip']").TextContent.Should().Contain("#copper");
        cut.FindAll(".validation-message").Should().BeEmpty();
        await cut.InvokeAsync(() => cut.Find("[data-testid='create-post-tag-chip']").Click());
        cut.FindAll("[data-testid='create-post-tag-chip']").Should().BeEmpty();
    }

    [Fact]
    public async Task Edit_OpensRecipeForOwnerAndSavesTextWithoutChangingDraftOrPhotos()
    {
        UpdatePostDto? saved = null;
        var js = AddComposerStubs(new StubPostService
        {
            GetByIdHandler = id => Task.FromResult(new PostDto
            {
                Id = id,
                Title = "First layers",
                Content = "Base coat applied",
                CreatedById = "user-1",
                ImageUrl = "/images/cover.jpg",
                Tags = [new TagDto { Name = "copper", Slug = "copper" }]
            }),
            UpdateHandler = (id, dto) =>
            {
                id.Should().Be(12);
                saved = dto;
                return Task.CompletedTask;
            }
        });
        js.LocalStorage[DraftStorageKey] = """{"title":"Another post"}""";
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/posts/12/edit?recipe=true");
        var cut = Render<Edit>(parameters => parameters.Add(page => page.Id, 12));
        cut.Find("#post-title").GetAttribute("value").Should().Be("First layers");
        cut.FindAll("input[type='file'], #post-project").Should().BeEmpty();
        cut.Find("#post-recipe").HasAttribute("hidden").Should().BeFalse();
        cut.Find("#post-paints-used").Change("Brown wash");
        cut.Find("#post-question").Change("Is the metal bright enough?");
        cut.Find("#post-inspiration").Change("Workshop");
        await cut.Find("form").SubmitAsync();
        saved.Should().NotBeNull();
        saved!.PaintsUsed.Should().Be("Brown wash");
        saved.FeedbackQuestion.Should().Be("Is the metal bright enough?");
        saved.InspiredBy.Should().Be("Workshop");
        saved.Content.Should().Be("Base coat applied");
        saved.Tags.Should().Equal("copper");
        js.LocalStorage[DraftStorageKey].Should().Contain("Another post");
        nav.Uri.Should().EndWith("/posts/12");
    }

    [Fact]
    public void Edit_WhenAnotherPainterOwnsPost_GoesToPublicPost()
    {
        AddComposerStubs();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/posts/10/edit");
        var cut = Render<Edit>(parameters => parameters.Add(page => page.Id, 10));
        cut.FindAll("form").Should().BeEmpty();
        nav.Uri.Should().EndWith("/posts/10");
    }

    private static ApiResult<PagedResult<HobbyProjectSummaryDto>?> ProjectPage(
        IReadOnlyList<HobbyProjectSummaryDto> projects,
        HobbyProjectQueryDto query) =>
        new(true, HttpStatusCode.OK, new PagedResult<HobbyProjectSummaryDto>
        {
            Items = projects,
            PageNumber = query.PageNumber,
            PageSize = query.PageSize,
            TotalCount = projects.Count
        });

    private static HobbyProjectSummaryDto ProjectSummary(int id, string title) => new()
    {
        Id = id,
        OwnerUserId = "user-1",
        OwnerUserName = "painter",
        OwnerDisplayName = "Painter",
        Title = title,
        Description = "A project available to the post composer.",
        Kind = HobbyProjectKinds.Army,
        Status = HobbyProjectStatuses.InProgress,
        IsPublic = true,
        UpdatedUtc = DateTime.UtcNow
    };

    private RecordingJsRuntime AddComposerStubs(StubPostService? postStub = null, StubSearchService? searchStub = null)
    {
        this.SetAuthenticatedUser("user-1", "painter");
        var js = new RecordingJsRuntime();
        Services.AddSingleton<IJSRuntime>(js);
        this.AddPostStub(postStub);
        this.AddSearchStub(searchStub);
        return js;
    }

    private static InputFileContent CreateImage(string fileName, string contentType) =>
        InputFileContent.CreateFromBinary(new byte[] { 1, 2, 3, 4 }, fileName, null, contentType);
}
