using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using MiniPainterHub.Common.DTOs;
using System.Globalization;
using System.Net.Http.Headers;

namespace MiniPainterHub.WebApp.Pages.Posts;

public partial class Create
{
    [Parameter] public PostDto? EditingPost { get; set; }
    [Parameter] public bool OpenRecipe { get; set; }
    [SupplyParameterFromQuery(Name = "projectId")] public int? RequestedProjectId { get; set; }

    protected override string DraftPrefix => "minipainterhub.createPostDraft";
    private CreatePostDto newPost = new();
    private ComposerPhotos? _photos;
    private ElementReference _title, _story, _paints, _projectSelect, _error;
    private IReadOnlyList<HobbyProjectSummaryDto> _availableProjects = [];
    private bool _projectsLoading;
    private bool _projectsFailed;
    private bool _requestedProjectUnavailable;
    private bool _recipeOpen;
    private bool _projectOpen;
    private bool _focusProject;
    private bool _focusError;
    private bool _titleMissing;
    private bool _storyMissing;
    private bool _isSubmitting;
    private bool _draftWasRestored;
    private bool _draftSaved;
    private string errorMessage = string.Empty;

    private bool IsEditing => EditingPost is not null;
    private string Heading => IsEditing ? "Edit post" : "New post";
    private bool PublishDisabled => _isSubmitting || _photos?.BlocksPublishing == true
        || _requestedProjectUnavailable || _projectsLoading;
    private HobbyProjectSummaryDto? SelectedProject => _availableProjects.FirstOrDefault(project => project.Id == newPost.ProjectId);
    private string RecipeSummary => new[] { newPost.PaintsUsed, newPost.Techniques, newPost.MiniatureName, newPost.TimeSpent, newPost.Difficulty }
        .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "Add paints and techniques";
    private string ProgressLabel => IsEditing ? "Saving changes" : _photos?.Count switch
    {
        null or 0 => "Publishing post",
        1 => "Uploading 1 photo",
        var count => $"Uploading {count} photos"
    };

    private static string Expanded(bool open) => open ? "true" : "false";
    private static string Chevron(bool open) => open ? "bi-chevron-up" : "bi-chevron-down";

    protected override void OnInitialized()
    {
        base.OnInitialized();
        if (EditingPost is { } post)
        {
            newPost = new CreatePostDto
            {
                Title = post.Title,
                Content = post.Content,
                MiniatureName = post.MiniatureName,
                PaintsUsed = post.PaintsUsed,
                Techniques = post.Techniques,
                Difficulty = post.Difficulty,
                TimeSpent = post.TimeSpent,
                FeedbackQuestion = post.FeedbackQuestion,
                InspiredBy = post.InspiredBy,
                Tags = post.Tags.Select(tag => tag.Name).ToList()
            };
            _recipeOpen = OpenRecipe;
        }
        else
        {
            _projectsLoading = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("domHelpers.configureTagEntry", _tagField);
            if (!IsEditing)
            {
                await RestoreDraftAsync();
                await LoadProjectsAsync();
            }
            else if (OpenRecipe)
            {
                await _paints.FocusAsync();
            }
        }

        if (_focusProject)
        {
            _focusProject = false;
            await _projectSelect.FocusAsync();
        }

        if (_focusError)
        {
            _focusError = false;
            await _error.FocusAsync();
        }
    }

    private async Task LoadProjectsAsync()
    {
        try
        {
            var result = await HobbyProjectService.GetMineAsync(new HobbyProjectQueryDto
            {
                IncludeArchived = true,
                PageNumber = 1,
                PageSize = HobbyProjectRules.MaxProjectsPerOwner
            });
            _projectsFailed = !result.Success || result.Value is null;
            if (!_projectsFailed)
            {
                _availableProjects = result.Value!.Items.Where(project => !project.IsArchived && !project.IsHidden).ToList();
            }
        }
        catch (HttpRequestException)
        {
            _projectsFailed = true;
        }

        if (RequestedProjectId.HasValue && RequestedProjectId != newPost.ProjectId)
        {
            newPost.ProjectId = RequestedProjectId;
            newPost.MilestoneLabel = null;
        }

        if (newPost.ProjectId.HasValue && SelectedProject is null)
        {
            _requestedProjectUnavailable = true;
            newPost.ProjectId = null;
            newPost.MilestoneLabel = null;
        }
        else if (RequestedProjectId.HasValue)
        {
            await PersistDraftAsync();
        }

        _projectsLoading = false;
        await InvokeAsync(StateHasChanged);
    }

    private void OpenProjects()
    {
        _projectOpen = true;
        _focusProject = true;
    }

    private async Task ProjectSelectionChangedAsync()
    {
        _requestedProjectUnavailable = false;
        newPost.MilestoneLabel = null;
        await PersistDraftAsync();
    }

    private Task ContinueWithoutRequestedProjectAsync()
    {
        newPost.ProjectId = null;
        return ProjectSelectionChangedAsync();
    }

    private void OnPhotosChanged() => errorMessage = string.Empty;

    private Task TitleChangedAsync()
    {
        _titleMissing &= string.IsNullOrWhiteSpace(newPost.Title);
        return PersistDraftAsync();
    }

    private Task StoryChangedAsync()
    {
        _storyMissing &= string.IsNullOrWhiteSpace(newPost.Content);
        return PersistDraftAsync();
    }

    private async Task SubmitAsync()
    {
        if (!await IsCurrentOwnerAsync() || PublishDisabled)
        {
            return;
        }

        _titleMissing = string.IsNullOrWhiteSpace(newPost.Title);
        _storyMissing = string.IsNullOrWhiteSpace(newPost.Content);
        if (_titleMissing || _storyMissing)
        {
            await (_titleMissing ? _title : _story).FocusAsync();
            return;
        }

        _isSubmitting = true;
        errorMessage = string.Empty;
        try
        {
            CommitTag(tagInput);
            tagInput = string.Empty;
            ResetSuggestions();
            if (EditingPost is { } original)
            {
                await PostService.UpdateAsync(original.Id, new UpdatePostDto
                {
                    Title = newPost.Title,
                    Content = newPost.Content,
                    MiniatureName = newPost.MiniatureName,
                    PaintsUsed = newPost.PaintsUsed,
                    Techniques = newPost.Techniques,
                    Difficulty = newPost.Difficulty,
                    TimeSpent = newPost.TimeSpent,
                    FeedbackQuestion = newPost.FeedbackQuestion,
                    InspiredBy = newPost.InspiredBy,
                    Tags = newPost.Tags
                }, DraftOwner);
                Nav.NavigateTo($"/posts/{original.Id}");
                return;
            }

            PostDto created;
            if (_photos is { Count: > 0 })
            {
                using var content = BuildMultipartContent(_photos.Files);
                created = await PostService.CreateWithImageAsync(content, DraftOwner);
            }
            else
            {
                created = await PostService.CreateAsync(newPost, DraftOwner);
            }

            await ClearDraftAsync();
            Nav.NavigateTo(newPost.ProjectId is int projectId
                ? $"/projects/{projectId}?view=diary#post-{created.Id}"
                : $"/posts/{created.Id}");
        }
        catch (Exception ex)
        {
            var reason = ex is InvalidOperationException ? ex.Message : "The connection dropped.";
            errorMessage = IsEditing || _photos?.Count == 0
                ? $"{reason} Your words are still here."
                : $"{reason} Your words and photos are still here.";
            _focusError = true;
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    private MultipartFormDataContent BuildMultipartContent(IEnumerable<IBrowserFile> images)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(newPost.Title ?? string.Empty), nameof(newPost.Title) },
            { new StringContent(newPost.Content ?? string.Empty), nameof(newPost.Content) }
        };
        AddStringContentIfNotBlank(content, nameof(newPost.MiniatureName), newPost.MiniatureName);
        AddStringContentIfNotBlank(content, nameof(newPost.PaintsUsed), newPost.PaintsUsed);
        AddStringContentIfNotBlank(content, nameof(newPost.Techniques), newPost.Techniques);
        AddStringContentIfNotBlank(content, nameof(newPost.Difficulty), newPost.Difficulty);
        AddStringContentIfNotBlank(content, nameof(newPost.TimeSpent), newPost.TimeSpent);
        AddStringContentIfNotBlank(content, nameof(newPost.FeedbackQuestion), newPost.FeedbackQuestion);
        AddStringContentIfNotBlank(content, nameof(newPost.InspiredBy), newPost.InspiredBy);
        if (newPost.ProjectId.HasValue)
        {
            content.Add(new StringContent(newPost.ProjectId.Value.ToString(CultureInfo.InvariantCulture)), "projectId");
        }
        AddStringContentIfNotBlank(content, "milestoneLabel", newPost.MilestoneLabel);

        foreach (var image in images)
        {
            var streamContent = new StreamContent(image.OpenReadStream(PostImageUploadRules.MaxUploadBytes));
            streamContent.Headers.ContentType = new MediaTypeHeaderValue(image.ContentType);
            content.Add(streamContent, "images", image.Name);
        }

        foreach (var tag in newPost.Tags)
        {
            content.Add(new StringContent(tag), "tags");
        }

        return content;
    }

    private static void AddStringContentIfNotBlank(MultipartFormDataContent content, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            content.Add(new StringContent(value), name);
        }
    }

    private async Task RestoreDraftAsync()
    {
        var draft = await ReadDraftAsync<CreatePostDraft>();
        if (draft is null || !draft.HasContent)
        {
            return;
        }

        newPost = new CreatePostDto
        {
            Title = draft.Title ?? string.Empty,
            Content = draft.Content ?? string.Empty,
            MiniatureName = draft.MiniatureName,
            PaintsUsed = draft.PaintsUsed,
            Techniques = draft.Techniques,
            Difficulty = draft.Difficulty,
            TimeSpent = draft.TimeSpent,
            FeedbackQuestion = draft.FeedbackQuestion,
            InspiredBy = draft.InspiredBy,
            ProjectId = draft.ProjectId,
            MilestoneLabel = draft.MilestoneLabel
        };
        foreach (var tag in (draft.Tags ?? string.Empty).Split(','))
        {
            CommitTag(tag);
        }

        _draftWasRestored = true;
        _draftSaved = true;
        await InvokeAsync(StateHasChanged);
    }

    private async Task PersistDraftAsync()
    {
        if (IsEditing)
        {
            return;
        }

        var draft = new CreatePostDraft
        {
            Title = newPost.Title,
            Content = newPost.Content,
            MiniatureName = newPost.MiniatureName,
            PaintsUsed = newPost.PaintsUsed,
            Techniques = newPost.Techniques,
            Difficulty = newPost.Difficulty,
            TimeSpent = newPost.TimeSpent,
            FeedbackQuestion = newPost.FeedbackQuestion,
            InspiredBy = newPost.InspiredBy,
            Tags = string.Join(", ", newPost.Tags.Append(tagInput).Where(tag => !string.IsNullOrWhiteSpace(tag))),
            ProjectId = newPost.ProjectId,
            MilestoneLabel = newPost.MilestoneLabel
        };
        if (draft.HasContent)
        {
            _draftSaved = await WriteDraftAsync(draft);
        }
        else
        {
            _draftSaved = false;
            await ClearDraftAsync();
        }
    }

    private async Task DiscardDraftAsync()
    {
        newPost = new CreatePostDto();
        tagInput = string.Empty;
        _draftWasRestored = _draftSaved = _titleMissing = _storyMissing = false;
        ResetSuggestions();
        await ClearDraftAsync();
        await _title.FocusAsync();
    }

    private void Cancel() => Nav.NavigateTo(EditingPost is { } post ? $"/posts/{post.Id}" : "/");

    public override async ValueTask DisposeAsync()
    {
        ResetSuggestions();
        await base.DisposeAsync();
    }

    private sealed class CreatePostDraft
    {
        public string? Title { get; set; }
        public string? Content { get; set; }
        public string? MiniatureName { get; set; }
        public string? PaintsUsed { get; set; }
        public string? Techniques { get; set; }
        public string? Difficulty { get; set; }
        public string? TimeSpent { get; set; }
        public string? FeedbackQuestion { get; set; }
        public string? InspiredBy { get; set; }
        public string? Tags { get; set; }
        public int? ProjectId { get; set; }
        public string? MilestoneLabel { get; set; }

        public bool HasContent =>
            !string.IsNullOrWhiteSpace(Title)
            || !string.IsNullOrWhiteSpace(Content)
            || !string.IsNullOrWhiteSpace(MiniatureName)
            || !string.IsNullOrWhiteSpace(PaintsUsed)
            || !string.IsNullOrWhiteSpace(Techniques)
            || !string.IsNullOrWhiteSpace(Difficulty)
            || !string.IsNullOrWhiteSpace(TimeSpent)
            || !string.IsNullOrWhiteSpace(FeedbackQuestion)
            || !string.IsNullOrWhiteSpace(InspiredBy)
            || !string.IsNullOrWhiteSpace(Tags)
            || ProjectId.HasValue
            || !string.IsNullOrWhiteSpace(MilestoneLabel);
    }
}
