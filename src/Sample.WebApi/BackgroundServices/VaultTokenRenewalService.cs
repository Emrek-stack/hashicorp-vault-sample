using Company.VaultClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Sample.WebApi.BackgroundServices;

public sealed class VaultTokenRenewalService : BackgroundService
{
    private readonly ICompanyVaultClient _vaultClient;
    private readonly ILogger<VaultTokenRenewalService> _logger;

    public VaultTokenRenewalService(ICompanyVaultClient vaultClient, ILogger<VaultTokenRenewalService> logger)
    {
        _vaultClient = vaultClient;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await _vaultClient.RenewTokenIfNeededAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to renew Vault token.");
            }
        }
    }
}
