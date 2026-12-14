namespace JobMatcherAI.Application.Features.JobScraping;

public interface IScrapingProgressNotifier
{
    Task NotifyProgressAsync(
        Guid profileId,
        string portal,
        string message,
        int jobsFoundCount,
        CancellationToken ct = default);

    Task NotifyCompletedAsync(
        Guid profileId,
        int totalNewJobs,
        int evaluatedJobsCount = 0,
        CancellationToken ct = default);

    Task NotifyErrorAsync(
        Guid profileId,
        string errorMessage,
        CancellationToken ct = default);
}
