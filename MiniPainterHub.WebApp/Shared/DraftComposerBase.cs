using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using System.Security.Claims;
using System.Text.Json;

namespace MiniPainterHub.WebApp.Shared;

public abstract class DraftComposerBase : ComponentBase, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    [Inject] protected IJSRuntime JS { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;
    [Inject] private AuthenticationStateProvider Auth { get; set; } = default!;

    protected abstract string DraftPrefix { get; }
    protected string DraftOwner { get; private set; } = string.Empty;
    private string StorageKey => $"{DraftPrefix}.v2.{DraftOwner}";
    private bool _closed;

    // WebAssembly can render before the initial token read completes.
    private Task _ownerReady = Task.CompletedTask;

    protected override void OnInitialized()
    {
        Auth.AuthenticationStateChanged += OnSessionChanged;
        _ownerReady = BindOwnerAsync();
    }

    private async Task BindOwnerAsync()
    {
        DraftOwner = await CurrentOwnerAsync() ?? string.Empty;
        if (DraftOwner.Length == 0)
        {
            CloseComposer();
        }
    }

    private async Task<string?> CurrentOwnerAsync()
    {
        var user = (await Auth.GetAuthenticationStateAsync()).User;
        var id = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return user.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(id) ? id : null;
    }

    private void OnSessionChanged(Task<AuthenticationState> _) => CloseComposer();

    private void CloseComposer()
    {
        if (!_closed)
        {
            _closed = true;
            Nav.NavigateTo("/login", forceLoad: true);
        }
    }

    protected async Task<bool> IsCurrentOwnerAsync()
    {
        await _ownerReady;
        if (!_closed && await CurrentOwnerAsync() == DraftOwner)
        {
            return !_closed;
        }

        CloseComposer();
        return false;
    }

    protected async Task<T?> ReadDraftAsync<T>() where T : class
    {
        if (!await IsCurrentOwnerAsync()) return null;
        try
        {
            var json = await JS.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            if (!string.IsNullOrWhiteSpace(json) && await IsCurrentOwnerAsync())
            {
                return JsonSerializer.Deserialize<T>(json, JsonOptions);
            }
        }
        catch (JsonException) { }
        catch (JSException) { }
        return null;
    }

    protected async Task<bool> WriteDraftAsync<T>(T draft)
    {
        if (!await IsCurrentOwnerAsync())
        {
            return false;
        }
        try
        {
            await JS.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonSerializer.Serialize(draft, JsonOptions));
            return true;
        }
        catch (JSException)
        {
            // Quota or storage restrictions must not prevent publishing.
            return false;
        }
    }

    protected async Task ClearDraftAsync()
    {
        if (!await IsCurrentOwnerAsync()) return;
        try
        {
            await JS.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        }
        catch (JSException) { } // A successful publish must still navigate.
    }

    public virtual ValueTask DisposeAsync()
    {
        _closed = true;
        Auth.AuthenticationStateChanged -= OnSessionChanged;
        return ValueTask.CompletedTask;
    }
}
