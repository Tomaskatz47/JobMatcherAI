using JobMatcherAI.Domain.Entities;
using JobMatcherAI.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobMatcherAI.Infrastructure.Persistence.Configurations;

public class CandidateProfileConfiguration : IEntityTypeConfiguration<CandidateProfile>
{
    public void Configure(EntityTypeBuilder<CandidateProfile> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.SessionId)
            .IsRequired();

        builder.HasIndex(x => x.SessionId)
            .IsUnique();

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

        var portalsConverter = new ValueConverter<List<PortalSource>, int[]>(
            v => v.Select(p => (int)p).ToArray(),
            v => v.Select(i => (PortalSource)i).ToList());

        var portalsComparer = new ValueComparer<List<PortalSource>>(
            (a, b) => a != null && b != null ? a.SequenceEqual(b) : a == b,
            v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
            v => v.ToList());

        builder.Property(x => x.AutoSearchEnabled)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.AutoSearchIntervalHours)
            .HasDefaultValue(24)
            .IsRequired();

        builder.Property(x => x.LastAutoSearchAt);

        builder.Property(x => x.PreferredPortals)
            .HasColumnType("integer[]")
            .HasConversion(portalsConverter, portalsComparer)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .IsRequired();

        builder.Property(x => x.LastAccessedAt)
            .IsRequired();
    }
}
