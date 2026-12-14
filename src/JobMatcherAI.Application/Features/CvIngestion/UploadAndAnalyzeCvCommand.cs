using FluentValidation;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Application.DTOs;
using JobMatcherAI.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobMatcherAI.Application.Features.CvIngestion;

public sealed record UploadAndAnalyzeCvCommand(
    Stream FileStream,
    string FileName,
    Guid SessionId) : IRequest<Guid>;

public sealed class UploadAndAnalyzeCvCommandValidator
    : AbstractValidator<UploadAndAnalyzeCvCommand>
{
    private static readonly string[] AllowedExtensions = [".pdf", ".docx"];

    public UploadAndAnalyzeCvCommandValidator()
    {
        RuleFor(x => x.FileStream)
            .NotNull()
            .WithMessage("El flujo del archivo del CV es obligatorio.");

        RuleFor(x => x.FileName)
            .NotEmpty()
            .WithMessage("El nombre del archivo es obligatorio.")
            .Must(HaveSupportedExtension)
            .WithMessage("Formato no soportado. Solo se admiten archivos .pdf y .docx.");

        RuleFor(x => x.SessionId)
            .NotEmpty()
            .WithMessage("El identificador de sesión es obligatorio.");
    }

    private static bool HaveSupportedExtension(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var extension = Path.GetExtension(fileName);
        return AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class UploadAndAnalyzeCvCommandHandler(
    ICvParserService cvParserService,
    ICvProfileExtractor profileExtractor,
    IEmbeddingService embeddingService,
    IApplicationDbContext dbContext) : IRequestHandler<UploadAndAnalyzeCvCommand, Guid>
{
    public async Task<Guid> Handle(
        UploadAndAnalyzeCvCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rawCvText = await cvParserService.ExtractTextAsync(
            request.FileStream,
            request.FileName,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(rawCvText))
        {
            throw new InvalidOperationException(
                "No se pudo extraer texto legible del CV proporcionado.");
        }

        var extracted = await profileExtractor.ExtractAsync(rawCvText, cancellationToken);

        var embeddingInput = BuildEmbeddingInput(extracted, rawCvText);
        var embedding = await embeddingService.GenerateEmbeddingAsync(
            embeddingInput,
            cancellationToken);

        var now = DateTime.UtcNow;
        var existingProfile = await dbContext.CandidateProfiles
            .FirstOrDefaultAsync(p => p.SessionId == request.SessionId, cancellationToken);

        if (existingProfile is not null)
        {
            var previousEvaluations = await dbContext.JobMatchEvaluations
                .Where(e => e.CandidateProfileId == existingProfile.Id)
                .ToListAsync(cancellationToken);

            if (previousEvaluations.Count > 0)
            {
                dbContext.JobMatchEvaluations.RemoveRange(previousEvaluations);
            }

            existingProfile.FullName = NormalizeOptional(extracted.FullName);
            existingProfile.PrimaryRoles = CleanList(extracted.PrimaryRoles);
            existingProfile.Seniority = NormalizeOptional(extracted.Seniority) ?? "Unspecified";
            existingProfile.TotalYearsExperience = extracted.TotalYearsExperience;
            existingProfile.HardSkills = CleanList(extracted.HardSkills);
            existingProfile.DomainExperience = CleanList(extracted.DomainExperience);
            existingProfile.Location = NormalizeOptional(extracted.Location);
            existingProfile.Languages = CleanList(extracted.Languages);
            existingProfile.SearchQueries = CleanList(extracted.SearchQueries);
            existingProfile.SemanticSummary = extracted.SemanticSummary?.Trim() ?? string.Empty;
            existingProfile.RawCvText = rawCvText;
            existingProfile.Embedding = embedding;
            existingProfile.UpdatedAt = now;
            existingProfile.LastAccessedAt = now;

            await dbContext.SaveChangesAsync(cancellationToken);
            return existingProfile.Id;
        }

        var candidateProfile = new CandidateProfile
        {
            Id = Guid.NewGuid(),
            SessionId = request.SessionId,
            FullName = NormalizeOptional(extracted.FullName),
            PrimaryRoles = CleanList(extracted.PrimaryRoles),
            Seniority = NormalizeOptional(extracted.Seniority) ?? "Unspecified",
            TotalYearsExperience = extracted.TotalYearsExperience,
            HardSkills = CleanList(extracted.HardSkills),
            DomainExperience = CleanList(extracted.DomainExperience),
            Location = NormalizeOptional(extracted.Location),
            Languages = CleanList(extracted.Languages),
            SearchQueries = CleanList(extracted.SearchQueries),
            SemanticSummary = extracted.SemanticSummary?.Trim() ?? string.Empty,
            RawCvText = rawCvText,
            Embedding = embedding,
            CreatedAt = now,
            UpdatedAt = now,
            LastAccessedAt = now
        };

        dbContext.CandidateProfiles.Add(candidateProfile);
        await dbContext.SaveChangesAsync(cancellationToken);

        return candidateProfile.Id;
    }

    private static string BuildEmbeddingInput(ExtractedProfileDto profile, string fallbackRawText)
    {
        var sections = new List<string>(3);

        if (!string.IsNullOrWhiteSpace(profile.SemanticSummary))
        {
            sections.Add(profile.SemanticSummary.Trim());
        }

        var hardSkills = CleanList(profile.HardSkills);
        if (hardSkills.Count > 0)
        {
            sections.Add($"Hard Skills: {string.Join(", ", hardSkills)}");
        }

        var primaryRoles = CleanList(profile.PrimaryRoles);
        if (primaryRoles.Count > 0)
        {
            sections.Add($"Primary Roles: {string.Join(", ", primaryRoles)}");
        }

        return sections.Count > 0
            ? string.Join(Environment.NewLine, sections)
            : fallbackRawText;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> CleanList(IEnumerable<string>? items) =>
        items is null
            ? []
            : items
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
}
