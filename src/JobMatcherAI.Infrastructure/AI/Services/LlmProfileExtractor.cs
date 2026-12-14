using System.ClientModel;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Application.DTOs;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.AI.Services;

public sealed class LlmProfileExtractor(
    IChatClient chatClient,
    ILogger<LlmProfileExtractor> logger) : ICvProfileExtractor
{
    private const string SystemPromptFileName = "extract_cv_profile_v1.txt";
    private const string UserPromptFileName = "extract_cv_user_v1.txt";

    public async Task<ExtractedProfileDto> ExtractAsync(
        string rawCvText,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawCvText);

        var promptsDirectory = Path.Combine(AppContext.BaseDirectory, "AI", "Prompts");
        var systemPromptPath = Path.Combine(promptsDirectory, SystemPromptFileName);

        if (!File.Exists(systemPromptPath))
        {
            throw new FileNotFoundException(
                $"No se encontró el archivo de system prompt requerido en '{systemPromptPath}'.",
                systemPromptPath);
        }

        var systemPrompt = await File.ReadAllTextAsync(systemPromptPath, ct);
        var userPrompt = await BuildUserPromptAsync(promptsDirectory, rawCvText, ct);

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, userPrompt)
        };

        var options = new ChatOptions
        {
            Temperature = 0.0f
        };

        logger.LogInformation(
            "Extrayendo perfil estructurado desde CV ({TextLength} caracteres) con Temperature=0.0.",
            rawCvText.Length);

        try
        {
            var response = await chatClient.GetResponseAsync<ExtractedProfileDto>(
                messages,
                options,
                cancellationToken: ct);

            return response.Result
                ?? throw new InvalidOperationException(
                    "El modelo de IA no devolvió un perfil estructurado válido.");
        }
        catch (ClientResultException ex)
        {
            var rawBody = ex.GetRawResponse()?.Content?.ToString();
            logger.LogError(
                ex,
                "Error HTTP {Status} al llamar al LLM (Chat) para extraer perfil. Respuesta: {RawBody}",
                ex.Status,
                rawBody);

            throw new InvalidOperationException(
                $"Error en Chat LLM (HTTP {ex.Status}): {rawBody ?? ex.Message}",
                ex);
        }
    }

    private static async Task<string> BuildUserPromptAsync(
        string promptsDirectory,
        string rawCvText,
        CancellationToken ct)
    {
        var userPromptPath = Path.Combine(promptsDirectory, UserPromptFileName);
        var currentDate = DateTime.UtcNow.ToString("yyyy-MM-dd");

        if (File.Exists(userPromptPath))
        {
            var template = await File.ReadAllTextAsync(userPromptPath, ct);
            return template
                .Replace("{{CURRENT_DATE}}", currentDate, StringComparison.Ordinal)
                .Replace("{{RAW_CV_TEXT}}", rawCvText, StringComparison.Ordinal);
        }

        return $"""
            Analiza el siguiente currículum y extrae el perfil estructurado siguiendo el esquema JSON definido.

            Fecha de referencia actual: {currentDate}

            <cv_text>
            {rawCvText}
            </cv_text>
            """;
    }
}
