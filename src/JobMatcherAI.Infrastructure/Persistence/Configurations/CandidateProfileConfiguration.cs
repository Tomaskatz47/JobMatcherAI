using JobMatcherAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobMatcherAI.Infrastructure.Persistence.Configurations;

public class CandidateProfileConfiguration : IEntityTypeConfiguration<CandidateProfile>
{
    public void Configure(EntityTypeBuilder<CandidateProfile> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FullName)
            .HasMaxLength(200);

        builder.Property(x => x.PrimaryRoles)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.Seniority)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.HardSkills)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.DomainExperience)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.Location)
            .HasMaxLength(200);

        builder.Property(x => x.Languages)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.SearchQueries)
            .HasColumnType("text[]")
            .IsRequired();

        builder.Property(x => x.SemanticSummary)
            .IsRequired();

        builder.Property(x => x.RawCvText)
            .IsRequired();

        builder.Property(x => x.Embedding)
            .HasColumnType("vector(1536)")
            .HasConversion(
                VectorValueConversion.FloatArrayToVectorConverter,
                VectorValueConversion.FloatArrayComparer);

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .IsRequired();
    }
}
