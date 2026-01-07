namespace Company.VaultClient.Options;

public sealed class VaultOptions
{
    public string BaseUrl { get; set; } = "";
    public string? Namespace { get; set; }
    public bool AllowInsecureDevTls { get; set; }
    public int RequestTimeoutSeconds { get; set; } = 15;
    public VaultAuthOptions Auth { get; set; } = new();
    public VaultRetryOptions Retry { get; set; } = new();
}

public sealed class VaultAuthOptions
{
    public AppRoleOptions AppRole { get; set; } = new();
}

public sealed class AppRoleOptions
{
    public string RoleId { get; set; } = "";
    public string SecretId { get; set; } = "";
}

public sealed class VaultRetryOptions
{
    public int SafeRequestRetryCount { get; set; } = 5;
    public int WriteRequestRetryCount { get; set; } = 2;
    public int CircuitBreakerFailureThreshold { get; set; } = 10;
    public int CircuitBreakerBreakSeconds { get; set; } = 30;
}
