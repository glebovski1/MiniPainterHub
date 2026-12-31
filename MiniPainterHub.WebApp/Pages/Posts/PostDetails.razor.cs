using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using System.Security.Claims;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Shared;
using MiniPainterHub.WebApp.Shared.Viewer;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace MiniPainterHub.WebApp.Pages.Posts;

/// <summary>
/// Coordinates the post details page, including post metadata, comments, moderation actions, and rich image viewer state.
/// </summary>
public partial class PostDetails
{
    /// <summary>
    /// Route-supplied post identifier used to load both the public post details and viewer-specific image data.
    /// </summary>
    [Parameter] public int PostId { get; set; }

    private CommentList? _commentList;
    private CommentList? _viewerCommentList;
    private PostDto? post;
    private PostViewerDto? viewer;
    private LikeDto? likes;
    private bool isLoading;
    private bool loadFailed;
    private bool _postModerationBusy;
    private string? _postModerationError;
    [CascadingParameter] private Task<AuthenticationState>? Authentication { get; set; }
    private string? _userId;
    private bool _signedIn;
    private bool _hidden;
    private bool _restored;
    private bool _following;
    private bool _followFailed;
    private PublicUserProfileDto? _author;
    private bool _showDelete;
    private bool _deleting;
    private string? _deleteError;
    private string _origin = "feed";
    private bool _returnToComposer;
    private bool _focusComposer;
    private bool IsOwnPost => _signedIn && _userId is not null && _userId == post?.CreatedById;
    private string MobileOrigin => _origin == "feed" ? "Feed" : _origin;
    private string DeleteDescription => $"It disappears from the feed{(post?.Project is { IsPublic: true } project ? $" and from {project.Title}" : "")}, along with its comments. You can't undo this.";
    private bool _isViewerOpen;
    private ViewerSideTab _viewerSideTab = ViewerSideTab.Info;
    private int _activeImageId;
    private bool _isCommentPlacementMode;
    private ViewerMarkDraftDto? _draftCommentMark;
    private int? _activeCommentId;
    private CommentMarkDto? _activeCommentMark;
    private int? _markLoadingCommentId;
    private int? _markErrorCommentId;
    private string? _markError;

    // Increments every time a comment-marker request is superseded so stale async responses cannot overwrite current state.
    private int _commentMarkRequestVersion;

    // Tracks when the page-level comment list must be refreshed after the viewer-owned list handled the immediate update.
    private bool _pageCommentsRefreshPending;

    // Caches loaded marker coordinates by comment id to avoid refetching marker data while the viewer stays on the page.
    private readonly Dictionary<int, CommentMarkDto> _commentMarkCache = new();

    private string ViewerInfoTabId => $"viewer-side-tab-info-{PostId}";
    private string ViewerCommentsTabId => $"viewer-side-tab-comments-{PostId}";
    private string ViewerInfoPanelId => $"viewer-side-panel-info-{PostId}";
    private string ViewerCommentsPanelId => $"viewer-side-panel-comments-{PostId}";

    private PostViewerImageDto? CurrentPreviewImage =>
        viewer?.Images.FirstOrDefault(image => image.Id == ResolvedActiveImageId) ?? viewer?.Images.FirstOrDefault();

    private string GetDetailImageAlt(PostViewerImageDto image)
    {
        var title = post?.Title ?? viewer?.Title ?? "Piece";
        if (viewer is null || viewer.Images.Count <= 1)
        {
            return title;
        }

        var index = viewer.Images.FindIndex(candidate => candidate.Id == image.Id);
        var imageNumber = index >= 0 ? index + 1 : 1;
        return $"{title}, image {imageNumber} of {viewer.Images.Count}";
    }

    private string GetThumbnailAccessibleName(int index)
    {
        var title = post?.Title ?? viewer?.Title ?? "Piece";
        var count = viewer?.Images.Count ?? 0;
        return $"Select {title}, image {index + 1} of {count}";
    }

    private int CurrentPreviewImageNumber => GetImageNumber(ResolvedActiveImageId) ?? 1;

    private int ResolvedActiveImageId =>
        viewer?.Images.Any(image => image.Id == _activeImageId) == true
            ? _activeImageId
            : viewer?.Images.FirstOrDefault()?.Id ?? 0;

    private ViewerSideTab PreferredViewerSideTab =>
        _isCommentPlacementMode || _draftCommentMark is not null || _activeCommentId.HasValue
            ? ViewerSideTab.Comments
            : ViewerSideTab.Info;

    private bool ShouldRenderViewerComments =>
        _viewerSideTab == ViewerSideTab.Comments
        || _isCommentPlacementMode
        || _draftCommentMark is not null
        || _activeCommentId.HasValue;

    private bool HasPaintRecipe =>
        post is not null
        && (!string.IsNullOrWhiteSpace(post.MiniatureName)
            || !string.IsNullOrWhiteSpace(post.PaintsUsed)
            || !string.IsNullOrWhiteSpace(post.Techniques)
            || !string.IsNullOrWhiteSpace(post.Difficulty)
            || !string.IsNullOrWhiteSpace(post.TimeSpent));

    private IEnumerable<RecipeDetailItem> PaintRecipeItems
    {
        get
        {
            if (post is null)
            {
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(post.MiniatureName))
            {
                yield return new RecipeDetailItem("Miniature", post.MiniatureName);
            }

            if (!string.IsNullOrWhiteSpace(post.PaintsUsed))
            {
                yield return new RecipeDetailItem("Paints used", post.PaintsUsed);
            }

            if (!string.IsNullOrWhiteSpace(post.Techniques))
            {
                yield return new RecipeDetailItem("Techniques", post.Techniques);
            }

            if (!string.IsNullOrWhiteSpace(post.Difficulty))
            {
                yield return new RecipeDetailItem("Difficulty", post.Difficulty);
            }

            if (!string.IsNullOrWhiteSpace(post.TimeSpent))
            {
                yield return new RecipeDetailItem("Time spent", post.TimeSpent);
            }
        }
    }

    private bool IsViewerCommentsSurfaceActive =>
        _isViewerOpen
        && _viewerSideTab == ViewerSideTab.Comments
        && ShouldRenderViewerComments;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        _hidden = _restored = _showDelete = _followFailed = false;
        _author = null;
        if (Authentication is not null)
        {
            var user = (await Authentication).User;
            _signedIn = user.Identity?.IsAuthenticated == true;
            _userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        }

        await LoadPostAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusComposer)
        {
            _focusComposer = false;
            await JS.InvokeVoidAsync("postNavigation.focusComposer");
        }
    }

    private async Task GoBackAsync()
    {
        if (!await JS.InvokeAsync<bool>("postNavigation.back"))
        {
            Nav.NavigateTo("/");
        }
    }

    private void ShowDelete()
    {
        _deleteError = null;
        _showDelete = true;
    }

    private void CloseDelete() => _showDelete = false;

    private async Task DeleteAsync()
    {
        if (!IsOwnPost || _deleting)
        {
            return;
        }

        _deleting = true;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/posts/{PostId}");
            if (await Api.SendAsync(request, new ApiRequestOptions { SuppressErrorNotifications = true }))
            {
                Nav.NavigateTo("/", replace: true);
                return;
            }

            _deleteError = "The post wasn't deleted. Try again.";
        }
        finally
        {
            _deleting = false;
        }
    }

    private async Task ToggleFollowAsync()
    {
        if (_author is not { } author || _following)
        {
            return;
        }

        _following = true;
        _followFailed = false;
        try
        {
            if (author.IsFollowing)
            {
                await Follows.UnfollowAsync(author.UserId);
            }
            else
            {
                await Follows.FollowAsync(author.UserId);
            }

            author.IsFollowing = !author.IsFollowing;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            _followFailed = true;
        }
        finally
        {
            _following = false;
        }
    }

    /// <summary>
    /// Loads the post, viewer, and initial like state in one server request.
    /// </summary>
    private async Task LoadPostAsync()
    {
        isLoading = true;
        loadFailed = false;
        _origin = await JS.InvokeAsync<string?>("postNavigation.origin") ?? "feed";

        try
        {
            var experienceResponse = await Api.SendForResultAsync<PostExperienceDto>(
                new HttpRequestMessage(HttpMethod.Get, $"api/posts/{PostId}/experience"),
                new ApiRequestOptions { SuppressErrorNotifications = true });

            if (experienceResponse.Success
                && experienceResponse.Value?.Post is not null
                && experienceResponse.Value.Viewer is not null
                && experienceResponse.Value.Likes is not null
                && experienceResponse.Value.Post.Id == PostId
                && experienceResponse.Value.Viewer.PostId == PostId)
            {
                post = experienceResponse.Value.Post;
                viewer = experienceResponse.Value.Viewer;
                likes = experienceResponse.Value.Likes;
                _activeImageId = viewer.Images.FirstOrDefault()?.Id ?? 0;
                _isViewerOpen = false;
                ResetCommentViewerState();
            }
            else
            {
                await LoadLegacyPostPayloadAsync(experienceResponse.StatusCode);
            }
        }
        catch
        {
            post = null;
            viewer = null;
            likes = null;
            loadFailed = true;
        }
        finally
        {
            isLoading = false;
        }

        if (post is { CreatedById.Length: > 0 } current)
        {
            _focusComposer = new Uri(Nav.Uri).Fragment == "#comments";
            StateHasChanged();
            var profile = await Api.SendForResultAsync<PublicUserProfileDto>(
                new HttpRequestMessage(HttpMethod.Get, $"api/profiles/{Uri.EscapeDataString(current.CreatedById)}"),
                new ApiRequestOptions { SuppressErrorNotifications = true });
            if (post == current && profile.Success)
            {
                _author = profile.Value;
            }
        }
    }

    private async Task LoadLegacyPostPayloadAsync(HttpStatusCode? experienceStatus)
    {
        var postTask = Api.SendForResultAsync<PostDto>(
            new HttpRequestMessage(HttpMethod.Get, $"api/posts/{PostId}"),
            new ApiRequestOptions { SuppressErrorNotifications = true });
        var viewerTask = Api.SendForResultAsync<PostViewerDto>(
            new HttpRequestMessage(HttpMethod.Get, $"api/posts/{PostId}/viewer"),
            new ApiRequestOptions { SuppressErrorNotifications = true });
        await Task.WhenAll(postTask, viewerTask);

        var postResponse = await postTask;
        var viewerResponse = await viewerTask;
        if (postResponse.Success && postResponse.Value is not null && viewerResponse.Success && viewerResponse.Value is not null)
        {
            post = postResponse.Value;
            viewer = viewerResponse.Value;
            likes = null;
            _activeImageId = viewer.Images.FirstOrDefault()?.Id ?? 0;
            _isViewerOpen = false;
            ResetCommentViewerState();
            return;
        }

        post = null;
        viewer = null;
        likes = null;
        loadFailed = (viewerResponse.StatusCode ?? postResponse.StatusCode ?? experienceStatus) != HttpStatusCode.NotFound;
    }

    /// <summary>
    /// Refreshes the active comment surface while preserving the viewer/page split between duplicate comment lists.
    /// </summary>
    private async Task ReloadCommentsAsync(int newCommentId)
    {
        if (IsViewerCommentsSurfaceActive && _viewerCommentList is not null)
        {
            await _viewerCommentList.ReloadAsync();
            _pageCommentsRefreshPending = _commentList is not null;
            return;
        }

        if (_commentList is not null)
        {
            await _commentList.ReloadAfterPostAsync(newCommentId);
            _pageCommentsRefreshPending = false;
        }
    }

    private void GoToLogin()
    {
        var returnUrl = Uri.EscapeDataString(Nav.Uri);
        Nav.NavigateTo($"/login?returnUrl={returnUrl}", true);
    }

    private Task HidePostAsync() => ModeratePostAsync(hide: true);

    private Task RestorePostAsync() => ModeratePostAsync(hide: false);

    /// <summary>
    /// Runs the inline moderation action and reloads page state so hidden/restored status is reflected immediately.
    /// </summary>
    private async Task ModeratePostAsync(bool hide)
    {
        _postModerationError = null;
        _restored = false;
        _postModerationBusy = true;

        try
        {
            var request = new ModerationActionRequestDto
            {
                Reason = "Inline moderation from post details."
            };

            var success = hide
                ? await ModerationService.HidePostAsync(PostId, request)
                : await ModerationService.RestorePostAsync(PostId, request);

            if (!success)
            {
                _postModerationError = "Moderation action failed.";
                return;
            }

            _hidden = hide;
            _restored = !hide;
        }
        finally
        {
            _postModerationBusy = false;
        }
    }

    private async Task HandleActiveImageChangedAsync(int imageId)
    {
        _activeImageId = imageId;

        if (_activeCommentId.HasValue && (_activeCommentMark is null || _activeCommentMark.PostImageId != imageId))
        {
            await ClearActiveCommentMarkAsync();
        }
    }

    private Task OpenViewerAsync()
    {
        if (viewer is null || viewer.Images.Count == 0)
        {
            return Task.CompletedTask;
        }

        _viewerSideTab = PreferredViewerSideTab;
        _activeImageId = ResolvedActiveImageId == 0 ? viewer.Images[0].Id : ResolvedActiveImageId;
        _isViewerOpen = true;
        return Task.CompletedTask;
    }

    private Task SelectPreviewImageAsync(int imageId)
    {
        return HandleActiveImageChangedAsync(imageId);
    }

    private async Task CloseViewerAsync()
    {
        _isViewerOpen = false;
        _viewerSideTab = ViewerSideTab.Info;
        await ClearActiveCommentMarkAsync();
        _markLoadingCommentId = null;
        _markErrorCommentId = null;
        _markError = null;

        if (_isCommentPlacementMode)
        {
            _isCommentPlacementMode = false;
        }

        if (_pageCommentsRefreshPending && _commentList is not null)
        {
            _pageCommentsRefreshPending = false;
            await _commentList.ReloadAsync();
        }
    }

    private Task BeginCommentPlacementAsync()
    {
        if (viewer is null || viewer.Images.Count == 0)
        {
            return Task.CompletedTask;
        }

        _returnToComposer = !_isViewerOpen;
        _viewerSideTab = ViewerSideTab.Comments;
        _isViewerOpen = true;
        _activeImageId = _draftCommentMark?.PostImageId ?? ResolvedActiveImageId;
        if (_activeImageId == 0)
        {
            _activeImageId = viewer.Images[0].Id;
        }

        _isCommentPlacementMode = true;
        _activeCommentMark = null;
        _activeCommentId = null;
        _markLoadingCommentId = null;
        _markErrorCommentId = null;
        _markError = null;
        _commentMarkRequestVersion++;
        return Task.CompletedTask;
    }

    private Task HandleCommentPlacementSelectedAsync(ViewerMarkDraftDto draft)
    {
        _viewerSideTab = ViewerSideTab.Comments;
        _draftCommentMark = draft;
        _activeImageId = draft.PostImageId;
        return CancelCommentPlacementAsync();
    }

    private Task CancelCommentPlacementAsync()
    {
        _isCommentPlacementMode = false;
        _focusComposer = _returnToComposer;
        _returnToComposer = false;
        return _focusComposer ? CloseViewerAsync() : Task.CompletedTask;
    }

    private Task RemoveDraftCommentMarkAsync()
    {
        _draftCommentMark = null;
        _isCommentPlacementMode = false;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Promotes a newly created marked comment into the active viewer marker without waiting for another fetch.
    /// </summary>
    private async Task HandleCommentAddedAsync(CommentDto createdComment)
    {
        _viewerSideTab = ViewerSideTab.Comments;

        if (_draftCommentMark is not null && createdComment.HasViewerMark)
        {
            var mark = new CommentMarkDto
            {
                CommentId = createdComment.Id,
                PostImageId = createdComment.MarkedPostImageId ?? _draftCommentMark.PostImageId,
                NormalizedX = _draftCommentMark.NormalizedX,
                NormalizedY = _draftCommentMark.NormalizedY
            };

            _commentMarkCache[createdComment.Id] = mark;
            _activeCommentId = createdComment.Id;
            _activeCommentMark = mark;
            _activeImageId = mark.PostImageId;
        }

        _draftCommentMark = null;
        _isCommentPlacementMode = false;
        _markError = null;
        _markErrorCommentId = null;
        _markLoadingCommentId = null;
        await ReloadCommentsAsync(createdComment.Id);
    }

    /// <summary>
    /// Toggles comment-marker focus and ignores stale marker loads when the user selects another comment first.
    /// </summary>
    private async Task ToggleCommentMarkAsync(CommentDto comment)
    {
        _viewerSideTab = ViewerSideTab.Comments;

        if (_activeCommentId == comment.Id)
        {
            await ClearActiveCommentMarkAsync();
            return;
        }

        _commentMarkRequestVersion++;
        var requestVersion = _commentMarkRequestVersion;

        if (comment.MarkedPostImageId.HasValue)
        {
            _activeImageId = comment.MarkedPostImageId.Value;
        }

        _isViewerOpen = true;
        _activeCommentId = comment.Id;
        _activeCommentMark = null;
        _markErrorCommentId = null;
        _markError = null;
        _markLoadingCommentId = comment.Id;
        _isCommentPlacementMode = false;

        if (!_commentMarkCache.TryGetValue(comment.Id, out var mark))
        {
            try
            {
                mark = await CommentMarkService.GetByCommentIdAsync(comment.Id, comment.IsDeleted);
            }
            catch
            {
                if (requestVersion != _commentMarkRequestVersion || _activeCommentId != comment.Id)
                {
                    return;
                }

                _markLoadingCommentId = null;
                _markErrorCommentId = comment.Id;
                _markError = "We couldn't show this marker right now.";
                return;
            }

            if (requestVersion != _commentMarkRequestVersion || _activeCommentId != comment.Id)
            {
                return;
            }

            _commentMarkCache[comment.Id] = mark;
        }

        _markLoadingCommentId = null;
        _markErrorCommentId = null;
        _markError = null;
        _activeCommentMark = mark;
        _activeImageId = mark.PostImageId;
    }

    /// <summary>
    /// Clears the active comment marker and invalidates any in-flight marker request.
    /// </summary>
    private Task ClearActiveCommentMarkAsync()
    {
        _commentMarkRequestVersion++;
        _activeCommentId = null;
        _activeCommentMark = null;
        _markLoadingCommentId = null;
        _markErrorCommentId = null;
        _markError = null;
        return Task.CompletedTask;
    }

    private int? GetImageNumber(int? postImageId)
    {
        if (viewer is null || !postImageId.HasValue)
        {
            return null;
        }

        var index = viewer.Images.FindIndex(image => image.Id == postImageId.Value);
        return index >= 0 ? index + 1 : null;
    }

    /// <summary>
    /// Resets all viewer/comment marker state when the page loads a different post or reloads the current post.
    /// </summary>
    private void ResetCommentViewerState()
    {
        _commentMarkCache.Clear();
        _isViewerOpen = false;
        _viewerSideTab = ViewerSideTab.Info;
        _activeCommentId = null;
        _activeCommentMark = null;
        _draftCommentMark = null;
        _isCommentPlacementMode = false;
        _markLoadingCommentId = null;
        _markErrorCommentId = null;
        _markError = null;
        _commentMarkRequestVersion = 0;
        _pageCommentsRefreshPending = false;
    }

    private static string GetThumbnailSource(PostViewerImageDto image) =>
        image.ThumbnailUrl
        ?? image.PreviewUrl
        ?? ReplaceVariantSuffix(image.ImageUrl, "_thumb.");

    private static string GetPreviewSource(PostViewerImageDto image) =>
        image.PreviewUrl
        ?? ReplaceVariantSuffix(image.ImageUrl, "_preview.");

    private static string ReplaceVariantSuffix(string? url, string replacement)
    {
        if (string.IsNullOrEmpty(url))
        {
            return string.Empty;
        }

        return url.Contains("_max.", StringComparison.OrdinalIgnoreCase)
            ? url.Replace("_max.", replacement, StringComparison.OrdinalIgnoreCase)
            : url;
    }

    private void SetViewerSideTab(ViewerSideTab tab)
    {
        _viewerSideTab = tab;
    }

    private enum ViewerSideTab
    {
        Info,
        Comments
    }

    private sealed record RecipeDetailItem(string Label, string Value);
}
