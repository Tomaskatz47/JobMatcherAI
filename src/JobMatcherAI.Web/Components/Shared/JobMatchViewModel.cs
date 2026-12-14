using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Web.Components.Shared;

public sealed class JobMatchViewModel
{
    public Guid JobId { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Company { get; init; } = string.Empty;

    public string? Location { get; init; }

    public string? Country { get; init; }

    public string? Modality { get; init; }

    public string? Description { get; init; }

    public PortalSource Source { get; init; }

    public string Url { get; init; } = string.Empty;

    public DateTime? PublishedAt { get; init; }

    public DateTime ScrapedAt { get; init; }

    public ApplicationStatus Status { get; set; }

    public int? FitScore { get; init; }

    public double? CosineSimilarity { get; init; }

    public List<string> MatchedSkills { get; init; } = [];

    public List<string> MissingGaps { get; init; } = [];

    public string? FitRationale { get; init; }

    public string? CvTailoringTip { get; init; }

    public bool IsEvaluated => FitScore.HasValue;
}

public sealed record StatusChange(Guid JobId, ApplicationStatus Status);

public static class UiLabels
{
    public static string Status(ApplicationStatus status) => status switch
    {
        ApplicationStatus.New => "Nueva",
        ApplicationStatus.Reviewed => "Revisada",
        ApplicationStatus.Applied => "Postulada",
        ApplicationStatus.Discarded => "Descartada",
        _ => status.ToString()
    };

    public static string PortalIcon(PortalSource source) => source switch
    {
        PortalSource.GetOnBoard => "🚀",
        PortalSource.Bumeran => "🏢",
        PortalSource.LinkedIn => "💼",
        PortalSource.Indeed => "🔎",
        PortalSource.ZonaJobs => "📋",
        _ => "🌐"
    };
}
