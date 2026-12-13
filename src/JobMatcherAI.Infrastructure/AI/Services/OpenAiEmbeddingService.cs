using JobMatcherAI.Application.Common.Interfaces;
using Microsoft.Extensions.AI;

namespace JobMatcherAI.Infrastructure.AI.Services;

public sealed class OpenAiEmbeddingService(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator) : IEmbeddingService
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

        var generated = await embeddingGenerator.GenerateAsync([text], options, ct);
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
