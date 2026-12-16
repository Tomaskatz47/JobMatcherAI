using JobMatcherAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobMatcherAI.Infrastructure.Persistence.Configurations;

public class JobPostingConfiguration : IEntityTypeConfiguration<JobPosting>
{
    public void Configure(EntityTypeBuilder<JobPosting> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalId)
            .HasMaxLength(250);

        builder.Property(x => x.ContentHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(x => new { x.CandidateProfileId, x.ContentHash })
            .IsUnique();

        builder.HasOne(x => x.CandidateProfile)
            .WithMany(x => x.JobPostings)
            .HasForeignKey(x => x.CandidateProfileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Source)
            .IsRequired();

        builder.Property(x => x.Title)
            .HasMaxLength(300)
            .IsRequired();

        builder.Property(x => x.Company)
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(x => x.Location)
            .HasMaxLength(250);

        builder.Property(x => x.Country)
            .HasMaxLength(100);

        builder.Property(x => x.Modality)
            .HasMaxLength(100);

        builder.Property(x => x.Description)
            .IsRequired();

        builder.Property(x => x.Url)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.ScrapedAt)
            .IsRequired();

        builder.Property(x => x.Status)
            .IsRequired();

        builder.Property(x => x.Embedding)
            .HasColumnType("vector(1536)")
            .HasConversion(
                VectorValueConversion.FloatArrayToVectorConverter,
                VectorValueConversion.FloatArrayComparer);

        builder.HasIndex(x => x.Embedding)
            .HasMethod("hnsw")
            .HasOperators("vector_cosine_ops");
    }
}
