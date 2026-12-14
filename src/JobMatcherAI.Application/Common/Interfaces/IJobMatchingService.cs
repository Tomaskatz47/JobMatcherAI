namespace JobMatcherAI.Application.Common.Interfaces;

public interface IJobMatchingService
{
    Task<int> EvaluatePendingJobsAsync(
        Guid candidateProfileId,
        int topN = 20,
        CancellationToken ct = default);
}
