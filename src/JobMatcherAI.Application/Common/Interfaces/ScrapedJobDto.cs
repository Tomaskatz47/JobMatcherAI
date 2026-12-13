using JobMatcherAI.Domain.Enums;

namespace JobMatcherAI.Application.Common.Interfaces;

public sealed record ScrapedJobDto(
    string? ExternalId,
    PortalSource Source,
    string Title,
    string Company,
    string? Location,
    string? Modality,
    string Description,
    string Url,
    DateTime? PublishedAt);
