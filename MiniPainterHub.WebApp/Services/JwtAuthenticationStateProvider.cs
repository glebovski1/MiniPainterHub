using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using MiniPainterHub.WebApp.Services.Auth;

namespace MiniPainterHub.WebApp.Services
{
    public class JwtAuthenticationStateProvider : AuthenticationStateProvider
    {
        private static readonly AuthenticationState AnonymousState = new(new ClaimsPrincipal(new ClaimsIdentity()));
        private readonly ITokenStore _tokenStore;

        public JwtAuthenticationStateProvider(ITokenStore tokenStore)
        {
            _tokenStore = tokenStore;
        }

        public override async Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            var token = await _tokenStore.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                return AnonymousState;
            }

            List<Claim> claims;
            try
            {
                claims = ParseClaimsFromJwt(token).ToList();
            }
            catch
            {
                await ClearPersistedTokenAsync();
                return AnonymousState;
            }

            if (IsExpired(claims))
            {
                await ClearPersistedTokenAsync();
                return AnonymousState;
            }

            var identity = new ClaimsIdentity(claims, "jwt");
            return new AuthenticationState(new ClaimsPrincipal(identity));
        }

        public void NotifyUserAuthentication(string? token)
        {
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }

        // Client-side account consistency only. The API still authenticates the token.
        internal static bool MatchesDraftOwner(string? token, string owner)
        {
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(owner)) return false;
            try
            {
                var claims = ParseClaimsFromJwt(token).ToList();
                return !IsExpired(claims)
                    && claims.SingleOrDefault(c => c.Type == ClaimTypes.NameIdentifier)?.Value == owner;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsExpired(IEnumerable<Claim> claims)
        {
            var expClaim = claims.FirstOrDefault(c => c.Type.Equals("exp", StringComparison.OrdinalIgnoreCase));
            if (expClaim is null || !long.TryParse(expClaim.Value, out var expSeconds))
            {
                return false;
            }

            var expiration = DateTimeOffset.FromUnixTimeSeconds(expSeconds);
            return expiration <= DateTimeOffset.UtcNow;
        }

        private Task ClearPersistedTokenAsync() => _tokenStore.ClearTokenAsync().AsTask();

        private static IEnumerable<Claim> ParseClaimsFromJwt(string jwt)
        {
            var payload = jwt.Split('.')[1];
            var jsonBytes = ParseBase64WithoutPadding(payload);
            var keyValuePairs = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonBytes)!;

            var claims = new List<Claim>();
            foreach (var kvp in keyValuePairs)
            {
                if (kvp.Key.Equals("role", StringComparison.OrdinalIgnoreCase) && kvp.Value is JsonElement roleElement)
                {
                    if (roleElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var roleItem in roleElement.EnumerateArray())
                        {
                            var role = roleItem.GetString();
                            if (!string.IsNullOrWhiteSpace(role))
                            {
                                claims.Add(new Claim(ClaimTypes.Role, role));
                                claims.Add(new Claim("role", role));
                            }
                        }

                        continue;
                    }

                    if (roleElement.ValueKind == JsonValueKind.String)
                    {
                        var role = roleElement.GetString();
                        if (!string.IsNullOrWhiteSpace(role))
                        {
                            claims.Add(new Claim(ClaimTypes.Role, role));
                            claims.Add(new Claim("role", role));
                        }

                        continue;
                    }
                }

                claims.Add(new Claim(kvp.Key, kvp.Value.ToString()!));
            }

            return claims;
        }

        private static byte[] ParseBase64WithoutPadding(string base64)
        {
            switch (base64.Length % 4)
            {
                case 2: base64 += "=="; break;
                case 3: base64 += "="; break;
            }
            return Convert.FromBase64String(base64);
        }
    }
}
