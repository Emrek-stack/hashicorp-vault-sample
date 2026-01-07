using System.Net;
using System.Net.Http;
using Polly;
using Polly.Contrib.WaitAndRetry;
using Polly.Extensions.Http;

namespace Company.VaultClient.Internal;

internal sealed class VaultPolicyHandler : DelegatingHandler
{
    private readonly IAsyncPolicy<HttpResponseMessage> _safePolicy;
    private readonly IAsyncPolicy<HttpResponseMessage> _writePolicy;

    public VaultPolicyHandler(int safeRetries, int writeRetries, int breakerFailures, TimeSpan breakerDuration)
    {
        _safePolicy = BuildPolicy(safeRetries, breakerFailures, breakerDuration);
        _writePolicy = BuildPolicy(writeRetries, breakerFailures, breakerDuration);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var isSafe = request.Method == HttpMethod.Get || request.Method == HttpMethod.Head;
        return (isSafe ? _safePolicy : _writePolicy).ExecuteAsync(ct => base.SendAsync(request, ct), cancellationToken);
    }

    private static IAsyncPolicy<HttpResponseMessage> BuildPolicy(int retries, int breakerFailures, TimeSpan breakerDuration)
    {
        var jitter = Backoff.DecorrelatedJitterBackoffV2(TimeSpan.FromMilliseconds(200), retries);
        var retryPolicy = HttpPolicyExtensions
            .HandleTransientHttpError()
            .OrResult(msg => msg.StatusCode == HttpStatusCode.TooManyRequests)
            .WaitAndRetryAsync(jitter);

        var breakerPolicy = HttpPolicyExtensions
            .HandleTransientHttpError()
            .OrResult(msg => msg.StatusCode == HttpStatusCode.TooManyRequests)
            .CircuitBreakerAsync(breakerFailures, breakerDuration);

        return Policy.WrapAsync(retryPolicy, breakerPolicy);
    }
}
