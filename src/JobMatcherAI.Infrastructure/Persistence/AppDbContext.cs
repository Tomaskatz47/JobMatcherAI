using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<CandidateProfile> CandidateProfiles => Set<CandidateProfile>();

    public DbSet<JobPosting> JobPostings => Set<JobPosting>();

    public DbSet<JobMatchEvaluation> JobMatchEvaluations => Set<JobMatchEvaluation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
