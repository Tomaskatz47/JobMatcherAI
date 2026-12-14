using System.ClientModel;
using JobMatcherAI.Application.Common.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.AI.Services;

public sealed class GeminiEmbeddingService(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger<GeminiEmbeddingService> logger) : IEmbeddingService
{
    public const int EmbeddingDimensions = 1536;

    public async Task<float[]> GenerateEmbeddingAsync(
        string text,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var options = new EmbeddingGenerationOptions
        {
            Dimensions = EmbeddingDimensions
        };

        GeneratedEmbeddings<Embedding<float>> generated;
        try
        {
            generated = await embeddingGenerator.GenerateAsync([text], options, ct);
        }
        catch (ClientResultException ex)
        {
            var rawBody = ex.GetRawResponse()?.Content?.ToString();
            logger.LogError(
                ex,
                "Error HTTP {Status} al generar embedding en Gemini. Respuesta: {RawBody}",
                ex.Status,
                rawBody);

            throw new InvalidOperationException(
                $"Error en Embeddings (HTTP {ex.Status}): {rawBody ?? ex.Message}",
                ex);
        }
        if (generated.Count == 0)
        {
            throw new InvalidOperationException(
                "El generador de embeddings no devolvió ningún vector.");
        }

        var vector = generated[0].Vector.ToArray();
        if (vector.Length != EmbeddingDimensions)
        {
            throw new InvalidOperationException(
                $"Dimensión de embedding inesperada: se esperaban {EmbeddingDimensions} dimensiones y se recibieron {vector.Length}.");
        }

        return vector;
    }
}
