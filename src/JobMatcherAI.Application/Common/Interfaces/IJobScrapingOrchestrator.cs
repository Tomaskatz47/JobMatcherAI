using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Application.Common.Interfaces;

public interface IJobScrapingOrchestrator
{
    Task RunScrapingPipelineAsync(
        Guid candidateProfileId,
        IReadOnlyList<PortalSource> selectedPortals,
        CancellationToken ct = default);
}
