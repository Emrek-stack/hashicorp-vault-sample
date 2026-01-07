using System.Text;
using System.Text.Json;
using Company.VaultClient.Internal;
using Company.VaultClient.Options;
using Microsoft.Extensions.Logging;

namespace Company.VaultClient;

public interface ICompanyVaultClient
{
    Task<T?> GetSecretAsync<T>(string path, CancellationToken cancellationToken = default);
    Task<JsonDocument> GetRawSecretAsync(string path, CancellationToken cancellationToken = default);
    Task PutSecretAsync(string path, object value, CancellationToken cancellationToken = default);
    Task<VaultHealthStatus> GetHealthAsync(CancellationToken cancellationToken = default);
    Task RenewTokenIfNeededAsync(CancellationToken cancellationToken = default);
    Task<DatabaseCredentials> GetDatabaseCredentialsAsync(string roleName, CancellationToken cancellationToken = default);
    Task<string> EncryptAsync(string keyName, string plaintext, CancellationToken cancellationToken = default);
    Task<string> DecryptAsync(string keyName, string ciphertext, CancellationToken cancellationToken = default);
}

public sealed class CompanyVaultClient : ICompanyVaultClient
{
    private readonly HttpClient _httpClient;
    private readonly ITokenProvider _tokenProvider;
    private readonly VaultOptions _options;
    private readonly ILogger<CompanyVaultClient> _logger;

    public CompanyVaultClient(HttpClient httpClient, ITokenProvider tokenProvider, VaultOptions options, ILogger<CompanyVaultClient> logger)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _options = options;
        _logger = logger;
    }

    public async Task<T?> GetSecretAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        var json = await GetRawSecretAsync(path, cancellationToken).ConfigureAwait(false);
        if (!json.RootElement.TryGetProperty("data", out var dataElement))
        {
            return default;
        }

        if (!dataElement.TryGetProperty("data", out var payload))
        {
            return default;
        }

        return payload.Deserialize<T>(VaultJson.Default);
    }

    public async Task<JsonDocument> GetRawSecretAsync(string path, CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/secret/data/{path.TrimStart('/')}");
        await AddAuthHeadersAsync(request, cancellationToken).ConfigureAwait(false);
        AddNamespaceHeader(request);

        _logger.LogDebug("Reading secret from {Path}", path);
        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonDocument.Parse(content);
    }

    public async Task PutSecretAsync(string path, object value, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            data = value
        };

        var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/secret/data/{path.TrimStart('/')}")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, VaultJson.Default), Encoding.UTF8, "application/json")
        };

        await AddAuthHeadersAsync(request, cancellationToken).ConfigureAwait(false);
        AddNamespaceHeader(request);

        _logger.LogInformation("Writing secret to {Path}", path);
        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public async Task<VaultHealthStatus> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/v1/sys/health?standbyok=true&perfstandbyok=true");
        AddNamespaceHeader(request);

        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            var doc = JsonDocument.Parse(content);
            return VaultHealthStatus.From(doc);
        }

        var status = new VaultHealthStatus(response.StatusCode, false, false, false, content);
        return status;
    }

    public Task RenewTokenIfNeededAsync(CancellationToken cancellationToken = default)
        => _tokenProvider.RenewIfNeededAsync(cancellationToken);

    public async Task<DatabaseCredentials> GetDatabaseCredentialsAsync(string roleName, CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/database/creds/{roleName}");
        await AddAuthHeadersAsync(request, cancellationToken).ConfigureAwait(false);
        AddNamespaceHeader(request);

        _logger.LogInformation("Requesting dynamic DB credentials for role {Role}", roleName);
        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var doc = JsonDocument.Parse(content);
        var data = doc.RootElement.GetProperty("data");
        return new DatabaseCredentials(
            data.GetProperty("username").GetString() ?? string.Empty,
            data.GetProperty("password").GetString() ?? string.Empty,
            data.TryGetProperty("ttl", out var ttl) ? ttl.GetInt32() : 0);
    }

    public async Task<string> EncryptAsync(string keyName, string plaintext, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            plaintext = Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext))
        };

        var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/transit/encrypt/{keyName}")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, VaultJson.Default), Encoding.UTF8, "application/json")
        };

        await AddAuthHeadersAsync(request, cancellationToken).ConfigureAwait(false);
        AddNamespaceHeader(request);

        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var doc = JsonDocument.Parse(content);
        return doc.RootElement.GetProperty("data").GetProperty("ciphertext").GetString() ?? string.Empty;
    }

    public async Task<string> DecryptAsync(string keyName, string ciphertext, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            ciphertext
        };

        var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/transit/decrypt/{keyName}")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, VaultJson.Default), Encoding.UTF8, "application/json")
        };

        await AddAuthHeadersAsync(request, cancellationToken).ConfigureAwait(false);
        AddNamespaceHeader(request);

        var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var doc = JsonDocument.Parse(content);
        var plaintext = doc.RootElement.GetProperty("data").GetProperty("plaintext").GetString() ?? string.Empty;
        var bytes = Convert.FromBase64String(plaintext);
        return Encoding.UTF8.GetString(bytes);
    }

    private async Task AddAuthHeadersAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await _tokenProvider.GetTokenAsync(cancellationToken).ConfigureAwait(false);
        request.Headers.Add("X-Vault-Token", token);
    }

    private void AddNamespaceHeader(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_options.Namespace))
        {
            request.Headers.Add("X-Vault-Namespace", _options.Namespace);
        }
    }
}

public sealed record VaultHealthStatus(
    System.Net.HttpStatusCode StatusCode,
    bool Initialized,
    bool Sealed,
    bool Standby,
    string Raw)
{
    public static VaultHealthStatus From(JsonDocument doc)
    {
        var root = doc.RootElement;
        return new VaultHealthStatus(
            System.Net.HttpStatusCode.OK,
            root.TryGetProperty("initialized", out var init) && init.GetBoolean(),
            root.TryGetProperty("sealed", out var sealedValue) && sealedValue.GetBoolean(),
            root.TryGetProperty("standby", out var standby) && standby.GetBoolean(),
            root.GetRawText());
    }
}

public sealed record DatabaseCredentials(string Username, string Password, int TtlSeconds);
