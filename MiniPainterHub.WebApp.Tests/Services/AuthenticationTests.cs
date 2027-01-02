using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Authorization;
using MiniPainterHub.Common.Auth;
using MiniPainterHub.WebApp.Services;
using MiniPainterHub.WebApp.Services.Auth;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Services;

public class AuthenticationTests
{
    [Fact]
    public async Task AuthService_LoginAsync_WhenTokenReturned_PersistsTokenAndRaisesAuthenticatedState()
    {
        var token = CreateJwtToken(new Dictionary<string, object?>
        {
            ["sub"] = "user-1",
            ["name"] = "artist",
            ["role"] = new[] { "Admin" },
            ["exp"] = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()
        });
        var handler = new RecordingHttpMessageHandler();
        var notifications = new NotificationRecorder();
        var apiClient = CreateApiClient(handler, notifications);
        var tokenStore = new RecordingTokenStore();
        var provider = new JwtAuthenticationStateProvider(tokenStore);
        var authStateChanged = CaptureNextAuthState(provider);
        handler.EnqueueJson(HttpStatusCode.OK, $"{{\"isSuccess\":true,\"token\":\"{token}\"}}");
        var service = new AuthService(apiClient, tokenStore, provider);

        var outcome = await service.LoginAsync(new LoginDto { UserName = "artist", Password = "User123!" });

        outcome.Should().Be(LoginOutcome.Success);
        tokenStore.Token.Should().Be(token);
        tokenStore.SetCalls.Should().Be(1);
        handler.Requests.Should().ContainSingle();
        handler.Requests[0].Uri.Should().Be(new Uri("https://example.test/api/auth/login"));
        handler.Requests[0].Body.Should().Contain("\"userName\":\"artist\"");
        var state = await authStateChanged;
        state.User.Identity?.IsAuthenticated.Should().BeTrue();
        state.User.FindFirst("sub")?.Value.Should().Be("user-1");
    }

    [Fact]
    public async Task AuthService_LoginAsync_WhenTokenMissing_ReturnsUnavailableWithoutPersistingState()
    {
        var handler = new RecordingHttpMessageHandler();
        var apiClient = CreateApiClient(handler, new NotificationRecorder());
        var tokenStore = new RecordingTokenStore();
        var provider = new JwtAuthenticationStateProvider(tokenStore);
        handler.EnqueueJson(HttpStatusCode.OK, """{"isSuccess":false}""");
        var service = new AuthService(apiClient, tokenStore, provider);

        var outcome = await service.LoginAsync(new LoginDto { UserName = "artist", Password = "bad-password" });

        outcome.Should().Be(LoginOutcome.Unavailable);
        tokenStore.Token.Should().BeNull();
        tokenStore.SetCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, LoginOutcome.ValidationFailure)]
    [InlineData(HttpStatusCode.Unauthorized, LoginOutcome.InvalidCredentials)]
    [InlineData(HttpStatusCode.Forbidden, LoginOutcome.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests, LoginOutcome.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, LoginOutcome.Unavailable)]
    public async Task AuthService_LoginAsync_WhenRequestFails_MapsOutcomeAndSuppressesGlobalNotifications(
        HttpStatusCode statusCode,
        LoginOutcome expectedOutcome)
    {
        var handler = new RecordingHttpMessageHandler();
        var notifications = new NotificationRecorder();
        var apiClient = CreateApiClient(handler, notifications);
        var tokenStore = new RecordingTokenStore();
        var service = new AuthService(apiClient, tokenStore, new JwtAuthenticationStateProvider(tokenStore));
        handler.EnqueueJson(
            statusCode,
            """{"title":"Sign-in failed","status":400,"errors":{"UserName":["Invalid"]}}""");

        var outcome = await service.LoginAsync(new LoginDto { UserName = "artist", Password = "User123!" });

        outcome.Should().Be(expectedOutcome);
        tokenStore.SetCalls.Should().Be(0);
        notifications.SuccessCalls.Should().BeEmpty();
        notifications.InfoCalls.Should().BeEmpty();
        notifications.WarningCalls.Should().BeEmpty();
        notifications.ErrorCalls.Should().BeEmpty();
        notifications.ValidationErrors.Should().BeEmpty();
    }

    [Fact]
    public void LoginDto_DefaultValuesAreSafeAndRequired()
    {
        var dto = new LoginDto();
        var validationResults = new List<ValidationResult>();

        var isValid = Validator.TryValidateObject(dto, new ValidationContext(dto), validationResults, validateAllProperties: true);

        dto.UserName.Should().BeEmpty();
        dto.Password.Should().BeEmpty();
        isValid.Should().BeFalse();
        validationResults.SelectMany(result => result.MemberNames)
            .Should().BeEquivalentTo(nameof(LoginDto.UserName), nameof(LoginDto.Password));
    }

    [Fact]
    public async Task AuthService_RegisterAsync_UsesRegisterEndpoint()
    {
        var handler = new RecordingHttpMessageHandler();
        var apiClient = CreateApiClient(handler, new NotificationRecorder());
        var tokenStore = new RecordingTokenStore();
        var service = new AuthService(apiClient, tokenStore, new JwtAuthenticationStateProvider(tokenStore));
        handler.EnqueueJson(
            HttpStatusCode.OK,
            """{"isSuccess":true,"requiresEmailConfirmation":true,"confirmationEmailSent":true}""");

        var outcome = await service.RegisterAsync(new RegisterDto
        {
            UserName = "artist",
            Email = "artist@example.test",
            Password = "User123!"
        });

        outcome.Should().Be(RegistrationOutcome.ConfirmationSent);
        handler.Requests.Should().ContainSingle();
        handler.Requests[0].Method.Should().Be(HttpMethod.Post);
        handler.Requests[0].Uri.Should().Be(new Uri("https://example.test/api/auth/register"));
        handler.Requests[0].Body.Should().Contain("\"email\":\"artist@example.test\"");
    }

    [Fact]
    public async Task AuthService_EmailConfirmationMethods_UseExpectedEndpoints()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.Accepted));
        var service = CreateAuthService(handler, out _);

        var confirm = await service.ConfirmEmailAsync(new ConfirmEmailDto { UserId = "user-1", Code = "token" });
        var resend = await service.ResendEmailConfirmationAsync(new ResendEmailConfirmationDto { Email = "artist@example.test" });

        confirm.Should().Be(EmailConfirmationOutcome.Success);
        resend.Should().Be(ResendEmailConfirmationOutcome.Accepted);
        handler.Requests.Select(request => (request.Method, request.Uri!.AbsolutePath)).Should().Equal(
            (HttpMethod.Post, "/api/auth/email/confirm"),
            (HttpMethod.Post, "/api/auth/email/resend"));
    }

    [Fact]
    public async Task AuthService_RegisterAsync_WhenDeliveryIsPending_ReturnsRecoveryOutcome()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            """{"isSuccess":true,"requiresEmailConfirmation":true,"confirmationEmailSent":false}""");
        var service = CreateAuthService(handler, out _);

        var outcome = await service.RegisterAsync(new RegisterDto
        {
            UserName = "artist",
            Email = "artist@example.test",
            Password = "User123!"
        });

        outcome.Should().Be(RegistrationOutcome.ConfirmationPendingDelivery);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, RegistrationOutcome.ValidationFailure)]
    [InlineData(HttpStatusCode.Forbidden, RegistrationOutcome.Paused)]
    [InlineData(HttpStatusCode.TooManyRequests, RegistrationOutcome.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, RegistrationOutcome.Unavailable)]
    public async Task AuthService_RegisterAsync_MapsFailureOutcomes(HttpStatusCode status, RegistrationOutcome expected)
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(status, """{"title":"Registration failed"}""");
        var service = CreateAuthService(handler, out _);

        var outcome = await service.RegisterAsync(new RegisterDto
        {
            UserName = "artist",
            Email = "artist@example.test",
            Password = "User123!"
        });

        outcome.Should().Be(expected);
    }

    [Fact]
    public async Task AuthService_ConfirmEmailAsync_WhenLinkIsRejected_ReturnsInvalidOutcome()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.BadRequest, """{"title":"Invalid link"}""");
        var service = CreateAuthService(handler, out _);

        var outcome = await service.ConfirmEmailAsync(new ConfirmEmailDto { UserId = "user-1", Code = "bad" });

        outcome.Should().Be(EmailConfirmationOutcome.InvalidOrExpired);
    }

    [Fact]
    public async Task AuthService_GetProvidersAsync_ReturnsGoogleAndPublicSupportConfiguration()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{"google":{"name":"Google","displayName":"Google","enabled":true},"discord":{"name":"Discord","displayName":"Discord","enabled":true},"supportEmail":"support@example.test"}""");
        var service = CreateAuthService(handler, out _);

        var providers = await service.GetProvidersAsync();

        providers.Google.Enabled.Should().BeTrue();
        providers.Discord.Enabled.Should().BeTrue();
        providers.SupportEmail.Should().Be("support@example.test");
        handler.Requests.Single().Uri.Should().Be(new Uri("https://example.test/api/auth/providers"));
    }

    [Fact]
    public async Task AuthService_ExchangeExternalAsync_WhenAuthenticated_AcceptsApplicationToken()
    {
        var token = CreateJwtToken(new Dictionary<string, object?>
        {
            ["sub"] = "google-user",
            ["name"] = "painter",
            ["exp"] = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()
        });
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $"{{\"outcome\":\"Authenticated\",\"token\":\"{token}\",\"returnUrl\":\"/support\"}}");
        var service = CreateAuthService(handler, out var tokenStore);

        var result = await service.ExchangeExternalAsync();

        result.Outcome.Should().Be(ExternalAuthClientOutcome.Authenticated);
        result.ReturnUrl.Should().Be("/support");
        tokenStore.Token.Should().Be(token);
        handler.Requests.Single().Uri.Should().Be(new Uri("https://example.test/api/auth/external/exchange"));
    }

    [Fact]
    public async Task AuthService_ExchangeExternalAsync_WhenHandleExpired_DoesNotPersistToken()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Gone, """{"title":"External sign-in expired","status":410}""");
        var service = CreateAuthService(handler, out var tokenStore);

        var result = await service.ExchangeExternalAsync();

        result.Outcome.Should().Be(ExternalAuthClientOutcome.Expired);
        tokenStore.SetCalls.Should().Be(0);
    }

    [Fact]
    public async Task AuthService_AccountMethodOperations_UseExpectedEndpoints()
    {
        var handler = new RecordingHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{"hasPassword":false,"googleConnected":true,"canDisconnectGoogle":false,"discordConnected":false,"canDisconnectDiscord":false}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"hasPassword":true,"googleConnected":true,"canDisconnectGoogle":true,"discordConnected":false,"canDisconnectDiscord":false}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"hasPassword":true,"googleConnected":false,"canDisconnectGoogle":false,"discordConnected":false,"canDisconnectDiscord":false}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"startUrl":"/api/auth/discord/start"}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"hasPassword":true,"googleConnected":false,"canDisconnectGoogle":false,"discordConnected":false,"canDisconnectDiscord":false}""");
        var service = CreateAuthService(handler, out _);

        (await service.GetSignInMethodsAsync())!.GoogleConnected.Should().BeTrue();
        (await service.SetPasswordAsync(new SetPasswordDto { NewPassword = "ValidPass123!" }))!.HasPassword.Should().BeTrue();
        (await service.DisconnectExternalAsync(ExternalAuthProviderNames.Google))!.GoogleConnected.Should().BeFalse();
        (await service.BeginExternalLinkAsync(ExternalAuthProviderNames.Discord))!.StartUrl.Should().Contain("discord");
        (await service.DisconnectExternalAsync(ExternalAuthProviderNames.Discord))!.DiscordConnected.Should().BeFalse();

        handler.Requests.Select(request => $"{request.Method} {request.Uri!.AbsolutePath}").Should().Equal(
            "GET /api/auth/sign-in-methods",
            "POST /api/auth/password/set",
            "DELETE /api/auth/google",
            "POST /api/auth/discord/link-intent",
            "DELETE /api/auth/discord");
    }

    [Fact]
    public async Task AuthService_LogoutAsync_ClearsTokenAndStillSignsOutDuringMaintenance()
    {
        var token = CreateJwtToken(new Dictionary<string, object?>
        {
            ["sub"] = "user-1",
            ["exp"] = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()
        });
        var handler = new RecordingHttpMessageHandler();
        var notifications = new NotificationRecorder();
        var apiClient = CreateApiClient(handler, notifications);
        var tokenStore = new RecordingTokenStore { Token = token };
        var provider = new JwtAuthenticationStateProvider(tokenStore);
        var authStateChanged = CaptureNextAuthState(provider);
        handler.EnqueueJson(HttpStatusCode.ServiceUnavailable, """{"title":"Maintenance","status":503}""");
        var service = new AuthService(apiClient, tokenStore, provider);

        await service.LogoutAsync();

        tokenStore.Token.Should().BeNull();
        tokenStore.ClearCalls.Should().Be(1);
        handler.Requests.Should().ContainSingle();
        handler.Requests[0].Method.Should().Be(HttpMethod.Delete);
        handler.Requests[0].Uri.Should().Be(new Uri("https://example.test/api/auth/maintenance-bypass"));
        notifications.ErrorCalls.Should().BeEmpty();
        var state = await authStateChanged;
        state.User.Identity?.IsAuthenticated.Should().BeFalse();
    }

    [Fact]
    public async Task JwtAuthenticationStateProvider_WhenTokenHasRoleArray_AddsRoleClaims()
    {
        var tokenStore = new RecordingTokenStore
        {
            Token = CreateJwtToken(new Dictionary<string, object?>
            {
                ["sub"] = "user-2",
                ["role"] = new[] { "Admin", "Moderator" },
                ["exp"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds()
            })
        };
        var provider = new JwtAuthenticationStateProvider(tokenStore);

        var state = await provider.GetAuthenticationStateAsync();

        state.User.Identity?.IsAuthenticated.Should().BeTrue();
        state.User.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Should().BeEquivalentTo("Admin", "Moderator");
        state.User.FindAll("role").Select(claim => claim.Value).Should().BeEquivalentTo("Admin", "Moderator");
    }

    [Fact]
    public async Task JwtAuthenticationStateProvider_WhenTokenIsExpired_ClearsStorageAndReturnsAnonymous()
    {
        var tokenStore = new RecordingTokenStore
        {
            Token = CreateJwtToken(new Dictionary<string, object?>
            {
                ["sub"] = "user-3",
                ["exp"] = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds()
            })
        };
        var provider = new JwtAuthenticationStateProvider(tokenStore);

        var state = await provider.GetAuthenticationStateAsync();

        state.User.Identity?.IsAuthenticated.Should().BeFalse();
        tokenStore.Token.Should().BeNull();
        tokenStore.ClearCalls.Should().Be(1);
    }

    [Fact]
    public async Task JwtAuthenticationStateProvider_WhenTokenIsInvalid_ClearsStoreAndReturnsAnonymous()
    {
        var tokenStore = new RecordingTokenStore { Token = "not-a-valid-jwt" };
        var provider = new JwtAuthenticationStateProvider(tokenStore);

        var state = await provider.GetAuthenticationStateAsync();

        state.User.Identity?.IsAuthenticated.Should().BeFalse();
        tokenStore.Token.Should().BeNull();
        tokenStore.ClearCalls.Should().Be(1);
    }

    private static ApiClient CreateApiClient(HttpMessageHandler handler, NotificationRecorder notifications)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://example.test/")
        };

        return new ApiClient(httpClient, notifications);
    }

    private static AuthService CreateAuthService(RecordingHttpMessageHandler handler, out RecordingTokenStore tokenStore)
    {
        tokenStore = new RecordingTokenStore();
        return new AuthService(
            CreateApiClient(handler, new NotificationRecorder()),
            tokenStore,
            new JwtAuthenticationStateProvider(tokenStore));
    }

    private static Task<AuthenticationState> CaptureNextAuthState(AuthenticationStateProvider provider)
    {
        var completion = new TaskCompletionSource<AuthenticationState>(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.AuthenticationStateChanged += async task =>
        {
            completion.TrySetResult(await task);
        };

        return completion.Task;
    }

    [Theory]
    [InlineData("another", 5)]
    [InlineData("owner", -5)]
    [InlineData("", 5)]
    public async Task ComposerRequests_RejectWrongOrExpiredBearerBeforeSending(string id, int minutes)
    {
        var handler = new RecordingHttpMessageHandler();
        var tokens = new RecordingTokenStore
        {
            Token = CreateJwtToken(new Dictionary<string, object?>
            {
                [ClaimTypes.NameIdentifier] = id,
                ["exp"] = DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeSeconds()
            })
        };
        var api = new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") },
            new NotificationRecorder(), tokenStore: tokens);
        var posts = new PostService(api);
        var projects = new HobbyProjectService(api);
        using var photos = new MultipartFormDataContent();

        await Assert.ThrowsAsync<InvalidOperationException>(() => posts.CreateAsync(new(), "owner"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => posts.CreateWithImageAsync(photos, "owner"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => projects.CreateAsync(new(), "owner"));
        handler.Requests.Should().BeEmpty();
    }

    internal static string CreateJwtToken(IReadOnlyDictionary<string, object?> payload)
    {
        static string Encode(object value)
        {
            var json = JsonSerializer.Serialize(value);
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        return $"{Encode(new { alg = "none", typ = "JWT" })}.{Encode(payload)}.signature";
    }
}
