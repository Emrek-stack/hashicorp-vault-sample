using System.Net;
using System.Net.Http;
using System.Text.Json;
using Company.VaultClient;
using Company.VaultClient.Internal;
using Company.VaultClient.Options;
using Microsoft.Extensions.Logging.Abstractions;
using RichardSzalay.MockHttp;
using Xunit;

namespace Company.VaultClient.Tests;

public sealed class VaultClientTests
{
    [Fact]
    public async Task GetSecretAsync_Deserializes_KvV2()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, "https://vault.test/v1/secret/data/app-config")
            .Respond("application/json", "{\"data\":{\"data\":{\"apiKey\":\"x\",\"featureFlag\":true,\"message\":\"hello\"}}}");

        var client = CreateClient(mock.ToHttpClient());
        var result = await client.GetSecretAsync<AppConfig>("app-config");

        Assert.NotNull(result);
        Assert.Equal("x", result!.ApiKey);
        Assert.True(result.FeatureFlag);
    }

    [Fact]
    public async Task PutSecretAsync_Sends_KvV2_Path()
    {
        var mock = new MockHttpMessageHandler();
        mock.Expect(HttpMethod.Post, "https://vault.test/v1/secret/data/app-config")
            .Respond(HttpStatusCode.NoContent);

        var client = CreateClient(mock.ToHttpClient());
        await client.PutSecretAsync("app-config", new { message = "ok" });

        mock.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task GetHealthAsync_Handles_Standby()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, "https://vault.test/v1/sys/health?standbyok=true&perfstandbyok=true")
            .Respond("application/json", "{\"initialized\":true,\"sealed\":false,\"standby\":true}");

        var client = CreateClient(mock.ToHttpClient());
        var status = await client.GetHealthAsync();

        Assert.True(status.Standby);
    }

    private static ICompanyVaultClient CreateClient(HttpClient http)
    {
        var options = new VaultOptions { BaseUrl = "https://vault.test" };
        var tokenProvider = new FakeTokenProvider();
        http.BaseAddress = new Uri(options.BaseUrl);
        return new CompanyVaultClient(http, tokenProvider, options, NullLogger<CompanyVaultClient>.Instance);
    }

    private sealed class FakeTokenProvider : ITokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken cancellationToken) => Task.FromResult("token");
        public Task<TokenInfo> GetTokenInfoAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new TokenInfo("token", DateTimeOffset.UtcNow.AddMinutes(1), true, 60));
        public Task RenewIfNeededAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed record AppConfig(string ApiKey, bool FeatureFlag, string Message);
}
