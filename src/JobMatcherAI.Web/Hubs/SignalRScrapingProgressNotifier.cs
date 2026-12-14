using JobMatcherAI.Application.Features.JobScraping;
using Microsoft.AspNetCore.SignalR;

namespace JobMatcherAI.Web.Hubs;

public sealed class SignalRScrapingProgressNotifier(
    IHubContext<ScrapingProgressHub> hubContext) : IScrapingProgressNotifier
{
    public const string ProgressEvent = "ScrapingProgress";
    public const string CompletedEvent = "ScrapingCompleted";
    public const string ErrorEvent = "ScrapingError";

    public Task NotifyProgressAsync(
        Guid profileId,
        string portal,
        string message,
        int jobsFoundCount,
        CancellationToken ct = default) =>
        hubContext.Clients
            .Group(profileId.ToString())
            .SendAsync(ProgressEvent, profileId, portal, message, jobsFoundCount, ct);

    public Task NotifyCompletedAsync(
        Guid profileId,
        int totalNewJobs,
        int evaluatedJobsCount = 0,
        CancellationToken ct = default) =>
        hubContext.Clients
            .Group(profileId.ToString())
            .SendAsync(CompletedEvent, profileId, totalNewJobs, evaluatedJobsCount, ct);

    public Task NotifyErrorAsync(
        Guid profileId,
        string errorMessage,
        CancellationToken ct = default) =>
        hubContext.Clients
            .Group(profileId.ToString())
            .SendAsync(ErrorEvent, profileId, errorMessage, ct);
}
