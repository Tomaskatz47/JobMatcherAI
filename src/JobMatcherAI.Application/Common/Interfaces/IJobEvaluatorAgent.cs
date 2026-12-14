using JobMatcherAI.Application.DTOs;
using JobMatcherAI.Domain.Entities;

namespace JobMatcherAI.Application.Common.Interfaces;

public interface IJobEvaluatorAgent
{
    Task<JobEvaluationDto> EvaluateFitAsync(
        CandidateProfile profile,
        JobPosting job,
        CancellationToken ct = default);
}
