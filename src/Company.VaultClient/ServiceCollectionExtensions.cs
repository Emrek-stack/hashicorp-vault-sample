using Company.VaultClient.Internal;
using Company.VaultClient.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Company.VaultClient;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCompanyVaultClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<VaultOptions>(configuration.GetSection("Vault"));
        services.AddSingleton(resolver => resolver.GetRequiredService<IOptions<VaultOptions>>().Value);

        services.AddTransient<VaultPolicyHandler>(sp =>
        {
            var options = sp.GetRequiredService<VaultOptions>();
            return new VaultPolicyHandler(
                options.Retry.SafeRequestRetryCount,
                options.Retry.WriteRequestRetryCount,
                options.Retry.CircuitBreakerFailureThreshold,
                TimeSpan.FromSeconds(options.Retry.CircuitBreakerBreakSeconds));
        });

        services.AddHttpClient<ICompanyVaultClient, CompanyVaultClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<VaultOptions>();
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
            client.DefaultRequestHeaders.Add("X-Vault-Request", "true");
        })
        .ConfigurePrimaryHttpMessageHandler(sp =>
        {
            var options = sp.GetRequiredService<VaultOptions>();
            var handler = new HttpClientHandler();
            if (options.AllowInsecureDevTls)
            {
                handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            }
            return handler;
        })
        .AddHttpMessageHandler<VaultPolicyHandler>();

        services.AddHttpClient<ITokenProvider, AppRoleTokenProvider>((sp, client) =>
        {
            var options = sp.GetRequiredService<VaultOptions>();
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds);
            client.DefaultRequestHeaders.Add("X-Vault-Request", "true");
        })
        .ConfigurePrimaryHttpMessageHandler(sp =>
        {
            var options = sp.GetRequiredService<VaultOptions>();
            var handler = new HttpClientHandler();
            if (options.AllowInsecureDevTls)
            {
                handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            }
            return handler;
        })
        .AddHttpMessageHandler<VaultPolicyHandler>();

        return services;
    }
}
