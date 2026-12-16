using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Domain.Entities;

public class CandidateProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SessionId { get; set; } = Guid.NewGuid();

    public string? FullName { get; set; }

    public List<string> PrimaryRoles { get; set; } = [];

    public string Seniority { get; set; } = string.Empty;

    public double? TotalYearsExperience { get; set; }

    public List<string> HardSkills { get; set; } = [];

    public List<string> DomainExperience { get; set; } = [];

    public string? Location { get; set; }

    public List<string> Languages { get; set; } = [];

    public List<string> SearchQueries { get; set; } = [];

    public string SemanticSummary { get; set; } = string.Empty;

    public string RawCvText { get; set; } = string.Empty;

    /// <summary>
    /// Vector embedding semántico (dimensión 1536). Mapeado a Pgvector.Vector en EF Core (Infrastructure).
    /// </summary>
    public float[]? Embedding { get; set; }

    public bool AutoSearchEnabled { get; set; } = false;

    public int AutoSearchIntervalHours { get; set; } = 24;

    public DateTime? LastAutoSearchAt { get; set; }

    public List<PortalSource> PreferredPortals { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public DateTime LastAccessedAt { get; set; } = DateTime.UtcNow;

    public ICollection<JobPosting> JobPostings { get; set; } = new List<JobPosting>();

    public ICollection<JobMatchEvaluation> MatchEvaluations { get; set; } = new List<JobMatchEvaluation>();
}
