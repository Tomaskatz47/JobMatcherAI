using System.Threading.Channels;

namespace JobMatcherAI.Application.Features.JobScraping;

public interface IScrapingTaskQueue
{
    ValueTask QueueScrapingJobAsync(ScrapingJobRequest request, CancellationToken ct = default);

    ValueTask<ScrapingJobRequest> DequeueAsync(CancellationToken ct = default);
}

public sealed class ScrapingTaskQueue : IScrapingTaskQueue
{
    private const int MaxQueueCapacity = 10;

    private readonly Channel<ScrapingJobRequest> _channel = Channel.CreateBounded<ScrapingJobRequest>(
        new BoundedChannelOptions(MaxQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ValueTask QueueScrapingJobAsync(ScrapingJobRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _channel.Writer.WriteAsync(request, ct);
    }

    public ValueTask<ScrapingJobRequest> DequeueAsync(CancellationToken ct = default) =>
        _channel.Reader.ReadAsync(ct);
}
