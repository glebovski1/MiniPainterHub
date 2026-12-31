using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using MiniPainterHub.Common.DTOs;

namespace MiniPainterHub.WebApp.Pages.Posts;

public partial class ComposerPhotos
{
    private const int MaxPhotos = PostImageUploadRules.MaxImagesPerPost;
    private const long MaxMegabytes = PostImageUploadRules.MaxUploadBytes / 1024 / 1024;
    private readonly List<Batch> _batches = [new()];
    private readonly List<Photo> _photos = [];
    private Photo? _selected;
    private Photo? _replacement;
    private ElementReference _zone;
    private bool _preparing;
    private bool _disposed;

    [Parameter] public bool Busy { get; set; }
    [Parameter] public EventCallback Changed { get; set; }

    public int Count => _photos.Count;
    public bool BlocksPublishing => _preparing || _photos.Any(photo => !photo.IsValid);
    public IEnumerable<IBrowserFile> Files => _photos.Select(photo => photo.File);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("domHelpers.enablePhotoDrop", _zone);
        }
    }

    private async Task ChooseAsync(Photo? replacement = null)
    {
        _replacement = replacement;
        await JS.InvokeVoidAsync("domHelpers.choosePhotos", _batches[0].Input.Element, replacement is null);
    }

    private async Task AddPhotosAsync(Batch batch, InputFileChangeEventArgs args)
    {
        if (args.FileCount == 0 || Busy || _preparing)
        {
            return;
        }

        _preparing = true;
        await Changed.InvokeAsync();
        var files = args.GetMultipleFiles(args.FileCount);
        var offset = _replacement is null ? _photos.Count : _photos.IndexOf(_replacement);
        var eligible = files.Select((file, index) => Validate(file, offset + index) is null).ToArray();
        string?[]? urls = null;
        var failed = false;
        try
        {
            urls = await JS.InvokeAsync<string?[]>("domHelpers.createPhotoPreviews", batch.Input.Element, eligible);
        }
        catch (JSException)
        {
            failed = true;
        }

        var incoming = files.Select((file, i) => new Photo(file, batch, urls?.ElementAtOrDefault(i)) { PreviewFailed = failed }).ToList();
        if (_disposed)
        {
            foreach (var photo in incoming)
            {
                await RevokeAsync(photo);
            }
            return;
        }

        _batches.Insert(0, new Batch());
        if (_replacement is { } previous && _photos.Contains(previous))
        {
            _photos.InsertRange(_photos.IndexOf(previous), incoming);
            await ForgetAsync(previous);
        }
        else
        {
            _photos.AddRange(incoming);
        }

        _replacement = null;
        _preparing = false;
        Refresh();
        await Changed.InvokeAsync();
    }

    private async Task PreviewFailedAsync(Photo photo)
    {
        photo.PreviewFailed = true;
        Refresh();
        await RevokeAsync(photo);
        await Changed.InvokeAsync();
    }

    private async Task RemoveAsync(Photo photo)
    {
        await ForgetAsync(photo);
        Refresh();
        await Changed.InvokeAsync();
    }

    private async Task ForgetAsync(Photo photo)
    {
        _photos.Remove(photo);
        if (_photos.All(item => item.Batch != photo.Batch))
        {
            _batches.Remove(photo.Batch);
        }

        await RevokeAsync(photo);
    }

    private void Move(Photo photo, int target)
    {
        if (target >= 0 && target < _photos.Count && _photos.Remove(photo))
        {
            _photos.Insert(target, photo);
            Refresh();
        }
    }

    private void Refresh()
    {
        for (var i = 0; i < _photos.Count; i++)
        {
            var photo = _photos[i];
            photo.Error = Validate(photo.File, i)
                ?? (photo.PreviewFailed ? $"{photo.File.Name} couldn't be displayed. Choose another photo." : null);
        }

        if (_selected is null || !_selected.IsValid || !_photos.Contains(_selected))
        {
            _selected = _photos.FirstOrDefault(item => item.IsValid);
        }
    }

    private static string? Validate(IBrowserFile file, int index)
    {
        if (index >= MaxPhotos)
        {
            return $"Remove {file.Name}. A post can include up to {MaxPhotos} photos.";
        }
        if (!PostImageUploadRules.IsAllowedContentType(file.ContentType))
        {
            return $"{file.Name} isn't supported. Use JPEG, PNG or WEBP.";
        }
        if (file.Size == 0)
        {
            return $"{file.Name} is empty. Choose another photo.";
        }
        if (file.Size > PostImageUploadRules.MaxUploadBytes)
        {
            return $"{file.Name} is {Math.Ceiling(file.Size / 1048576d)} MB. The limit is {MaxMegabytes} MB.";
        }

        return null;
    }

    private async ValueTask RevokeAsync(Photo photo)
    {
        if (photo.Url is { } url)
        {
            photo.Url = null;
            await JS.InvokeVoidAsync("URL.revokeObjectURL", url);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        foreach (var photo in _photos)
        {
            await RevokeAsync(photo);
        }
    }

    private sealed class Batch
    {
        public InputFile Input { get; set; } = default!;
    }

    private sealed class Photo(IBrowserFile file, Batch batch, string? url)
    {
        public IBrowserFile File { get; } = file;
        public Batch Batch { get; } = batch;
        public string? Url { get; set; } = url;
        public bool PreviewFailed { get; set; }
        public string? Error { get; set; }
        public bool IsValid => Error is null;
    }
}
