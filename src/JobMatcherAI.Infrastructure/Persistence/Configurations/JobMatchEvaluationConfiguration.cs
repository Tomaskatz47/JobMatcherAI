using JobMatcherAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobMatcherAI.Infrastructure.Persistence.Configurations;

public class JobMatchEvaluationConfiguration : IEntityTypeConfiguration<JobMatchEvaluation>
{
    public void Configure(EntityTypeBuilder<JobMatchEvaluation> builder)
    {
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.CandidateProfileId, x.JobPostingId })
            .IsUnique();

        builder.Property(x => x.CosineSimilarity)
            .IsRequired();

        builder.Property(x => x.AiFitScore)
            .IsRequired();

        builder.Property(x => x.MatchedSkills)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.MissingGaps)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.FitRationale)
            .IsRequired();

        builder.Property(x => x.CvTailoringTip)
            .IsRequired();

        builder.Property(x => x.EvaluatedAt)
            .IsRequired();

        builder.HasOne(x => x.CandidateProfile)
            .WithMany(x => x.MatchEvaluations)
            .HasForeignKey(x => x.CandidateProfileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.JobPosting)
            .WithMany(x => x.MatchEvaluations)
            .HasForeignKey(x => x.JobPostingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
