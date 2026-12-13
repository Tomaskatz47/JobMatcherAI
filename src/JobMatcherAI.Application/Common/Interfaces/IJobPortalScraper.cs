using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Application.Common.Interfaces;

public interface IJobPortalScraper
{
    PortalSource Source { get; }

    Task<IReadOnlyList<ScrapedJobDto>> ScrapeAsync(
        IReadOnlyList<string> searchQueries,
        int maxResultsPerQuery = 15,
        CancellationToken ct = default);
}
