using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Company.VaultClient.Health;

public sealed class VaultHealthCheck : IHealthCheck
{
    private readonly ICompanyVaultClient _client;

    public VaultHealthCheck(ICompanyVaultClient client)
    {
        _client = client;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var status = await _client.GetHealthAsync(cancellationToken).ConfigureAwait(false);
        if (status.Sealed)
        {
            return HealthCheckResult.Unhealthy("Vault is sealed.");
        }

        if (!status.Initialized)
        {
            return HealthCheckResult.Unhealthy("Vault is not initialized.");
        }

        if (status.Standby)
        {
            return HealthCheckResult.Degraded("Vault is standby.");
        }

        return HealthCheckResult.Healthy("Vault is active.");
    }
}
