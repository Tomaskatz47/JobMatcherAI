using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Application.Features.JobScraping;

public sealed record ScrapingJobRequest(
    Guid CandidateProfileId,
    IReadOnlyList<PortalSource> SelectedPortals,
    string? ConnectionId = null);
