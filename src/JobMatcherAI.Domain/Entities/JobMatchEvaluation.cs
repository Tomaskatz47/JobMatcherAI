namespace JobMatcherAI.Domain.Entities;

public class JobMatchEvaluation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CandidateProfileId { get; set; }

    public Guid JobPostingId { get; set; }

    public double CosineSimilarity { get; set; }

    /// <summary>
    /// Puntaje de ajuste calculado por IA en rango 0 a 100.
    /// </summary>
    public int AiFitScore { get; set; }

    public List<string> MatchedSkills { get; set; } = [];

    public List<string> MissingGaps { get; set; } = [];

    public string FitRationale { get; set; } = string.Empty;

    public string CvTailoringTip { get; set; } = string.Empty;

    public DateTime EvaluatedAt { get; set; } = DateTime.UtcNow;

    public CandidateProfile CandidateProfile { get; set; } = null!;

    public JobPosting JobPosting { get; set; } = null!;
}
