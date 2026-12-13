using JobMatcherAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<CandidateProfile> CandidateProfiles { get; }

    DbSet<JobPosting> JobPostings { get; }

    DbSet<JobMatchEvaluation> JobMatchEvaluations { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
