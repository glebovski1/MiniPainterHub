using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MiniPainterHub.Common.DTOs;

namespace MiniPainterHub.WebApp.Pages.Posts;

public partial class Create
{
    private const int TagSuggestionPageSize = 6;
    private ElementReference _tagField;
    private string tagInput = string.Empty;
    private bool _tagsOpen;
    private bool _tagSuggestionsLoading;
    private bool _dismissedSuggestions;
    private string? _tagSuggestionMessage;
    private CancellationTokenSource? _tagSuggestionCts;
    private IReadOnlyList<SearchTagResultDto> _tagSuggestions = [];
    private string CurrentTag => tagInput.Trim().TrimStart('#');
    private string TagSummary => string.Join(", ", newPost.Tags.Select(tag => $"#{tag}"));
    private bool ShowSuggestions => !_dismissedSuggestions && !_tagSuggestionsLoading
        && (_tagSuggestions.Count > 0 || CanCreateTag);
    private bool CanCreateTag => CurrentTag.Length > 0 && !newPost.Tags.Contains(CurrentTag, StringComparer.OrdinalIgnoreCase)
        && !_tagSuggestions.Any(tag => tag.Name.Equals(CurrentTag, StringComparison.OrdinalIgnoreCase));

    private void ToggleTags()
    {
        _tagsOpen = !_tagsOpen;
        if (!_tagsOpen)
        {
            CommitTag(tagInput);
            tagInput = string.Empty;
            ResetSuggestions();
        }
    }

    private void CommitTag(string value)
    {
        var tag = value.Trim().TrimStart('#');
        if (tag.Length > 0 && newPost.Tags.Count < TagRules.MaxTagsPerPost
            && !newPost.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
        {
            newPost.Tags.Add(tag);
        }
    }

    private async Task OnTagsInputAsync(ChangeEventArgs args)
    {
        ResetSuggestions();
        var parts = (args.Value?.ToString() ?? string.Empty).Split(',');
        foreach (var tag in parts[..^1])
        {
            CommitTag(tag);
        }

        tagInput = newPost.Tags.Count < TagRules.MaxTagsPerPost ? parts[^1].TrimStart() : string.Empty;
        _dismissedSuggestions = false;
        await PersistDraftAsync();
        if (CurrentTag.Length < 2)
        {
            return;
        }

        _tagSuggestionCts = new CancellationTokenSource();
        var token = _tagSuggestionCts.Token;
        _tagSuggestionsLoading = true;
        StateHasChanged();

        try
        {
            await Task.Delay(300, token);
            var result = await SearchService.SearchTagsAsync(CurrentTag, 1, TagSuggestionPageSize, token);
            token.ThrowIfCancellationRequested();
            if (result.Success && result.Value is not null)
            {
                _tagSuggestions = result.Value.Items
                    .Where(tag => !newPost.Tags.Contains(tag.Name, StringComparer.OrdinalIgnoreCase))
                    .Take(TagSuggestionPageSize)
                    .ToList();
            }
            else
            {
                _tagSuggestionMessage = "Suggestions are unavailable. You can still type tags manually.";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (HttpRequestException) when (!token.IsCancellationRequested)
        {
            _tagSuggestionMessage = "Suggestions are unavailable. You can still type tags manually.";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _tagSuggestionsLoading = false;
            }
        }
    }

    private void ResetSuggestions()
    {
        _tagSuggestionCts?.Cancel();
        _tagSuggestionCts?.Dispose();
        _tagSuggestionCts = null;
        _tagSuggestions = [];
        _tagSuggestionsLoading = false;
        _tagSuggestionMessage = null;
        _dismissedSuggestions = true;
    }

    private async Task OnTagKeyAsync(KeyboardEventArgs key)
    {
        if (key.Key == "Enter")
        {
            await AddTagAsync(tagInput);
        }
        else if (key.Key == "Escape")
        {
            ResetSuggestions();
        }
    }

    private async Task AddTagAsync(string value)
    {
        CommitTag(value);
        tagInput = string.Empty;
        ResetSuggestions();
        await PersistDraftAsync();
        if (newPost.Tags.Count < TagRules.MaxTagsPerPost)
        {
            await _tagField.FocusAsync();
        }
    }

    private async Task RemoveTagAsync(string tag)
    {
        newPost.Tags.Remove(tag);
        await PersistDraftAsync();
    }
}
