namespace JobMatcherAI.Infrastructure.Scraping.Common;

public sealed class ScraperResiliencePolicies : IDisposable
{
    private const int MinDelayMs = 1500;
    private const int MaxDelayMs = 3500;

    private readonly SemaphoreSlim _portalConcurrencyGate = new(2, 2);

    public async Task<T> ExecuteWithPortalConcurrencyLimitAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await _portalConcurrencyGate.WaitAsync(ct);
        try
        {
            return await operation(ct);
        }
        finally
        {
            _portalConcurrencyGate.Release();
        }
    }

    public Task DelayBetweenSearchesAsync(CancellationToken ct = default)
    {
        var delayMs = Random.Shared.Next(MinDelayMs, MaxDelayMs);
        return Task.Delay(delayMs, ct);
    }

    public void Dispose() => _portalConcurrencyGate.Dispose();
}
