using Company.VaultClient;
using Microsoft.AspNetCore.Mvc;

namespace Sample.WebApi.Controllers;

[ApiController]
[Route("api/crypto")]
public sealed class CryptoController : ControllerBase
{
    private readonly ICompanyVaultClient _vaultClient;

    public CryptoController(ICompanyVaultClient vaultClient)
    {
        _vaultClient = vaultClient;
    }

    [HttpGet("encrypt")]
    public async Task<ActionResult<string>> Encrypt([FromQuery] string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return BadRequest("text is required");
        }

        var cipher = await _vaultClient.EncryptAsync("webapi", text, cancellationToken);
        return Ok(cipher);
    }

    [HttpGet("decrypt")]
    public async Task<ActionResult<string>> Decrypt([FromQuery] string cipher, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(cipher))
        {
            return BadRequest("cipher is required");
        }

        var plain = await _vaultClient.DecryptAsync("webapi", cipher, cancellationToken);
        return Ok(plain);
    }
}
