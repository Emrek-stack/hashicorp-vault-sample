using Company.VaultClient;
using Company.VaultClient.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Company.VaultClient.IntegrationTests;

public sealed class VaultIntegrationTests
{
    [Fact]
    public async Task KvV2_ReadWrite_Works()
    {
        var baseUrl = Environment.GetEnvironmentVariable("VAULT_BASE_URL");
        var roleId = Environment.GetEnvironmentVariable("VAULT_ROLE_ID");
        var secretId = Environment.GetEnvironmentVariable("VAULT_SECRET_ID");
        var allowInsecure = Environment.GetEnvironmentVariable("VAULT_ALLOW_INSECURE") ?? "true";

        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(roleId) || string.IsNullOrWhiteSpace(secretId))
        {
            return;
        }

        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Vault:BaseUrl"] = baseUrl,
                ["Vault:AllowInsecureDevTls"] = allowInsecure,
                ["Vault:Auth:AppRole:RoleId"] = roleId,
                ["Vault:Auth:AppRole:SecretId"] = secretId
            })
            .Build();

        services.AddCompanyVaultClient(config);
        var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<ICompanyVaultClient>();

        await client.PutSecretAsync("app-config", new { message = "integration" });
        var doc = await client.GetRawSecretAsync("app-config");
        var data = doc.RootElement.GetProperty("data").GetProperty("data").GetProperty("message").GetString();
        Assert.Equal("integration", data);
    }
}
