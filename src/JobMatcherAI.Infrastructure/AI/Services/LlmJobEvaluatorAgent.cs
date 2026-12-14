using System.ClientModel;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Application.DTOs;
using JobMatcherAI.Domain.Entities;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.AI.Services;

public sealed class LlmJobEvaluatorAgent(
    IChatClient chatClient,
    ILogger<LlmJobEvaluatorAgent> logger) : IJobEvaluatorAgent
{
    private const string SystemPromptFileName = "evaluate_job_fit_v1.txt";
    private const int MaxJobDescriptionLength = 8000;

    public async Task<JobEvaluationDto> EvaluateFitAsync(
        CandidateProfile profile,
        JobPosting job,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(job);

        var promptPath = Path.Combine(AppContext.BaseDirectory, "AI", "Prompts", SystemPromptFileName);
        if (!File.Exists(promptPath))
        {
            throw new FileNotFoundException(
                $"No se encontró el archivo de system prompt requerido en '{promptPath}'.",
                promptPath);
        }

        var systemPrompt = await File.ReadAllTextAsync(promptPath, ct);
        var userPrompt = BuildUserPrompt(profile, job);

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, userPrompt)
        };

        var options = new ChatOptions
        {
            Temperature = 0.1f
        };

        try
        {
            var response = await chatClient.GetResponseAsync<JobEvaluationDto>(
                messages,
                options,
                cancellationToken: ct);

            var dto = response.Result
                ?? throw new InvalidOperationException(
                    "El modelo de IA no devolvió una evaluación estructurada válida.");

            return dto with
            {
                FitScore = Math.Clamp(dto.FitScore, 0, 100)
            };
        }
        catch (ClientResultException ex)
        {
            var rawBody = ex.GetRawResponse()?.Content?.ToString();
            logger.LogError(
                ex,
                "Error HTTP {Status} al evaluar vacante '{JobTitle}' ({Company}). Respuesta: {RawBody}",
                ex.Status,
                job.Title,
                job.Company,
                rawBody);

            throw new InvalidOperationException(
                $"Error en LLM Judge (HTTP {ex.Status}): {rawBody ?? ex.Message}",
                ex);
        }
    }

    private static string BuildUserPrompt(CandidateProfile profile, JobPosting job)
    {
        var description = job.Description.Length > MaxJobDescriptionLength
            ? job.Description[..MaxJobDescriptionLength]
            : job.Description;

        return $"""
            Evalúa la compatibilidad entre el siguiente candidato y la oferta laboral.

            <candidate_profile>
            Nombre: {profile.FullName ?? "No especificado"}
            Roles principales: {FormatList(profile.PrimaryRoles)}
            Seniority: {profile.Seniority}
            Años de experiencia: {(profile.TotalYearsExperience.HasValue ? $"{profile.TotalYearsExperience:0.#}" : "No especificado")}
            Hard Skills: {FormatList(profile.HardSkills)}
            Dominios de negocio: {FormatList(profile.DomainExperience)}
            Ubicación: {profile.Location ?? "No especificada"}
            Idiomas: {FormatList(profile.Languages)}
            Resumen profesional: {profile.SemanticSummary}
            </candidate_profile>

            <job_posting>
            Título: {job.Title}
            Empresa: {job.Company}
            Portal: {job.Source}
            Ubicación: {job.Location ?? "No especificada"}
            Modalidad: {job.Modality ?? "No especificada"}
            Descripción:
            {description}
            </job_posting>
            """;
    }

    private static string FormatList(IReadOnlyCollection<string> items) =>
        items.Count > 0 ? string.Join(", ", items) : "Ninguno especificado";
}
