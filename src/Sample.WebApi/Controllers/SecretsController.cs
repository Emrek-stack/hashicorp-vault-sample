using Company.VaultClient;
using Microsoft.AspNetCore.Mvc;

namespace Sample.WebApi.Controllers;

[ApiController]
[Route("api/secrets")]
public sealed class SecretsController : ControllerBase
{
    private readonly ICompanyVaultClient _vaultClient;

    public SecretsController(ICompanyVaultClient vaultClient)
    {
        _vaultClient = vaultClient;
    }

    [HttpGet("app-config")]
    public async Task<ActionResult<AppConfig>> GetAppConfig(CancellationToken cancellationToken)
    {
        var config = await _vaultClient.GetSecretAsync<AppConfig>("app-config", cancellationToken);
        if (config is null)
        {
            return NotFound();
        }

        return Ok(config);
    }

    [HttpPost("app-config")]
    public async Task<IActionResult> PutAppConfig([FromBody] AppConfig config, CancellationToken cancellationToken)
    {
        await _vaultClient.PutSecretAsync("app-config", config, cancellationToken);
        return NoContent();
    }
}

public sealed record AppConfig(string ApiKey, bool FeatureFlag, string Message);
