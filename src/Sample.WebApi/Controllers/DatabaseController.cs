using Company.VaultClient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Sample.WebApi.Controllers;

[ApiController]
[Route("api/db")]
public sealed class DatabaseController : ControllerBase
{
    private readonly ICompanyVaultClient _vaultClient;
    private readonly DatabaseOptions _options;
    private readonly IConfiguration _configuration;

    public DatabaseController(ICompanyVaultClient vaultClient, IOptions<DatabaseOptions> options, IConfiguration configuration)
    {
        _vaultClient = vaultClient;
        _options = options.Value;
        _configuration = configuration;
    }

    [HttpGet("whoami")]
    public async Task<ActionResult<string>> WhoAmI(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return NotFound("Database integration disabled.");
        }

        var creds = await _vaultClient.GetDatabaseCredentialsAsync(_options.RoleName, cancellationToken);
        var db = _configuration.GetValue<string>("POSTGRES_DB") ?? "appdb";
        var host = _configuration.GetValue<string>("POSTGRES_HOST") ?? "localhost";
        var port = _configuration.GetValue<int?>("POSTGRES_PORT") ?? 5432;

        var connString = $"Host={host};Port={port};Database={db};Username={creds.Username};Password={creds.Password};SSL Mode=Disable";

        await using var conn = new NpgsqlConnection(connString);
        await conn.OpenAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("select current_user", conn);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Ok(result?.ToString());
    }
}

public sealed class DatabaseOptions
{
    public bool Enabled { get; set; }
    public string RoleName { get; set; } = "webapi";
}
