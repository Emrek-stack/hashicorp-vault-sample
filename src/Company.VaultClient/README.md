# Company.VaultClient

A typed Vault client for .NET that supports AppRole auth, KV v2 secrets, health checks, retries, and token renewal.

## Install

```bash
 dotnet add package Company.VaultClient
```

## Configure

```json
{
  "Vault": {
    "BaseUrl": "https://localhost:8443",
    "AllowInsecureDevTls": true,
    "Auth": {
      "AppRole": {
        "RoleId": "${VAULT_ROLE_ID}",
        "SecretId": "${VAULT_SECRET_ID}"
      }
    }
  }
}
```

## Usage

```csharp
builder.Services.AddCompanyVaultClient(builder.Configuration);

var client = app.Services.GetRequiredService<ICompanyVaultClient>();
var config = await client.GetSecretAsync<AppConfig>("app-config");
```

## Health Checks

```csharp
builder.Services.AddHealthChecks().AddCheck<VaultHealthCheck>("vault");
```

## Token Renewal

```csharp
await client.RenewTokenIfNeededAsync();
```

Notes:
- KV v2 paths are `secret/data/<path>` under the hood.
- Secret values are never logged.
- Use `AllowInsecureDevTls` only for local development with self-signed certs.
