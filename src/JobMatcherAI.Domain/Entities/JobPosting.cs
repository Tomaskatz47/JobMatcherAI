using System.Security.Cryptography;
using System.Text;
using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Domain.Entities;

public class JobPosting
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? ExternalId { get; set; }

    public string ContentHash { get; set; } = string.Empty;

    public PortalSource Source { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Company { get; set; } = string.Empty;

    public string? Location { get; set; }

    public string? Modality { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public DateTime? PublishedAt { get; set; }

    public DateTime ScrapedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Vector embedding semántico (dimensión 1536). Mapeado a Pgvector.Vector en EF Core (Infrastructure).
    /// </summary>
    public float[]? Embedding { get; set; }

    public ApplicationStatus Status { get; set; } = ApplicationStatus.New;

    public ICollection<JobMatchEvaluation> MatchEvaluations { get; set; } = new List<JobMatchEvaluation>();

    public static string ComputeHash(string company, string title, string? location)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(title);

        var normalizedCompany = company.Trim().ToLowerInvariant();
        var normalizedTitle = title.Trim().ToLowerInvariant();
        var normalizedLocation = (location ?? string.Empty).Trim().ToLowerInvariant();

        var payload = $"{normalizedCompany}|{normalizedTitle}|{normalizedLocation}";
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));

        return Convert.ToHexStringLower(hashBytes);
    }
}
