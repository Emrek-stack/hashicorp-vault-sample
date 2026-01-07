using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Company.VaultClient.Options;

namespace Company.VaultClient.Internal;

public interface ITokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
    Task<TokenInfo> GetTokenInfoAsync(CancellationToken cancellationToken);
    Task RenewIfNeededAsync(CancellationToken cancellationToken);
}

public sealed record TokenInfo(string Token, DateTimeOffset? ExpiresAt, bool Renewable, int LeaseDurationSeconds);

internal sealed class AppRoleTokenProvider : ITokenProvider
{
    private readonly HttpClient _httpClient;
    private readonly VaultOptions _options;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private TokenInfo? _cached;

    public AppRoleTokenProvider(HttpClient httpClient, VaultOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var info = await GetTokenInfoAsync(cancellationToken).ConfigureAwait(false);
        return info.Token;
    }

    public async Task<TokenInfo> GetTokenInfoAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cached is null || IsExpiring(_cached))
            {
                _cached = await LoginAsync(cancellationToken).ConfigureAwait(false);
            }

            return _cached;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RenewIfNeededAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cached is null)
            {
                _cached = await LoginAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!IsExpiring(_cached))
            {
                return;
            }

            if (!_cached.Renewable)
            {
                _cached = await LoginAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            var renew = await RenewAsync(_cached.Token, cancellationToken).ConfigureAwait(false);
            _cached = renew;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static bool IsExpiring(TokenInfo info)
    {
        if (info.ExpiresAt is null)
        {
            return false;
        }

        return info.ExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(30);
    }

    private async Task<TokenInfo> LoginAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Auth.AppRole.RoleId) || string.IsNullOrWhiteSpace(_options.Auth.AppRole.SecretId))
        {
            throw new InvalidOperationException("AppRole credentials are missing.");
        }

        var payload = new
        {
            role_id = _options.Auth.AppRole.RoleId,
            secret_id = _options.Auth.AppRole.SecretId
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/approle/login")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, VaultJson.Default), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(_options.Namespace))
        {
            request.Headers.Add("X-Vault-Namespace", _options.Namespace);
        }

        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var auth = JsonSerializer.Deserialize<AuthResponse>(json, VaultJson.Default)?.Auth
            ?? throw new InvalidOperationException("Vault auth response missing token.");

        return ToTokenInfo(auth);
    }

    private async Task<TokenInfo> RenewAsync(string token, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/token/renew-self");
        request.Headers.Add("X-Vault-Token", token);
        if (!string.IsNullOrWhiteSpace(_options.Namespace))
        {
            request.Headers.Add("X-Vault-Namespace", _options.Namespace);
        }

        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return await LoginAsync(cancellationToken).ConfigureAwait(false);
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var auth = JsonSerializer.Deserialize<AuthResponse>(json, VaultJson.Default)?.Auth;
        return auth is null ? await LoginAsync(cancellationToken).ConfigureAwait(false) : ToTokenInfo(auth);
    }

    private static TokenInfo ToTokenInfo(AuthBlock auth)
    {
        var expiresAt = auth.LeaseDurationSeconds > 0
            ? DateTimeOffset.UtcNow.AddSeconds(auth.LeaseDurationSeconds)
            : (DateTimeOffset?)null;

        return new TokenInfo(auth.ClientToken, expiresAt, auth.Renewable, auth.LeaseDurationSeconds);
    }

    private sealed class AuthResponse
    {
        public AuthBlock? Auth { get; set; }
    }

    private sealed class AuthBlock
    {
        [System.Text.Json.Serialization.JsonPropertyName("client_token")]
        public string ClientToken { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("renewable")]
        public bool Renewable { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("lease_duration")]
        public int LeaseDurationSeconds { get; set; }
    }
}
