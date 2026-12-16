using System.Diagnostics;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Entities;
using JobMatcherAI.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace JobMatcherAI.Infrastructure.AI.Services;

public sealed class JobMatchingService(
    IApplicationDbContext dbContext,
    IEmbeddingService embeddingService,
    IJobEvaluatorAgent evaluatorAgent,
    ILogger<JobMatchingService> logger) : IJobMatchingService
{
    private const int MaxJudgeConcurrency = 3;

    public async Task<int> EvaluatePendingJobsAsync(
        Guid candidateProfileId,
        int topN = 20,
        CancellationToken ct = default)
    {
        if (topN <= 0)
        {
            return 0;
        }

        using var activity = JobMatcherDiagnostics.PipelineActivitySource.StartActivity("EvaluatePendingJobs");
        activity?.SetTag("candidate_profile_id", candidateProfileId);
        activity?.SetTag("top_n", topN);

        var profile = await dbContext.CandidateProfiles
            .FirstOrDefaultAsync(p => p.Id == candidateProfileId, ct)
            ?? throw new InvalidOperationException(
                $"No se encontró el CandidateProfile con Id '{candidateProfileId}'.");

        if (profile.Embedding is null || profile.Embedding.Length == 0)
        {
            var embeddingInput = BuildProfileEmbeddingInput(profile);
            profile.Embedding = await embeddingService.GenerateEmbeddingAsync(embeddingInput, ct);
            profile.UpdatedAt = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(ct);
        }

        var profileVector = new Vector(profile.Embedding);

        var candidates = await dbContext.JobPostings
            .AsNoTracking()
            .Where(j => j.CandidateProfileId == candidateProfileId && j.Embedding != null)
            .Where(j => !dbContext.JobMatchEvaluations
                .Any(e => e.CandidateProfileId == candidateProfileId && e.JobPostingId == j.Id))
            .OrderBy(j => ((Vector)(object)j.Embedding!).CosineDistance(profileVector))
            .Take(topN)
            .Select(j => new
            {
                Job = j,
                Distance = ((Vector)(object)j.Embedding!).CosineDistance(profileVector)
            })
            .ToListAsync(ct);

        activity?.SetTag("candidates.found", candidates.Count);

        if (candidates.Count == 0)
        {
            logger.LogInformation(
                "No hay vacantes pendientes con embedding para evaluar para el perfil '{ProfileId}'.",
                candidateProfileId);
            return 0;
        }

        using var gate = new SemaphoreSlim(MaxJudgeConcurrency, MaxJudgeConcurrency);
        var evaluatedResults = new System.Collections.Concurrent.ConcurrentBag<JobMatchEvaluation>();

        var tasks = candidates.Select(async item =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var evaluationDto = await evaluatorAgent.EvaluateFitAsync(profile, item.Job, ct);
                var similarity = Math.Clamp(1.0 - item.Distance, 0.0, 1.0);
                var fitScore = Math.Clamp(evaluationDto.FitScore, 0, 100);

                JobMatcherDiagnostics.JobsEvaluatedHistogram.Record(
                    fitScore,
                    new KeyValuePair<string, object?>("portal", item.Job.Source.ToString()));

                evaluatedResults.Add(new JobMatchEvaluation
                {
                    Id = Guid.NewGuid(),
                    CandidateProfileId = candidateProfileId,
                    JobPostingId = item.Job.Id,
                    CosineSimilarity = similarity,
                    AiFitScore = fitScore,
                    MatchedSkills = evaluationDto.MatchedSkills,
                    MissingGaps = evaluationDto.MissingGaps,
                    FitRationale = evaluationDto.FitRationale,
                    CvTailoringTip = evaluationDto.CvTailoringTip,
                    EvaluatedAt = DateTime.UtcNow
                });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Error al evaluar la vacante '{JobTitle}' ({JobId}) con LLM Judge.",
                    item.Job.Title,
                    item.Job.Id);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);

        if (evaluatedResults.IsEmpty)
        {
            return 0;
        }

        dbContext.JobMatchEvaluations.AddRange(evaluatedResults);
        await dbContext.SaveChangesAsync(ct);

        activity?.SetTag("evaluated.count", evaluatedResults.Count);

        logger.LogInformation(
            "Evaluación completada para perfil '{ProfileId}': {Count} vacantes evaluadas.",
            candidateProfileId,
            evaluatedResults.Count);

        return evaluatedResults.Count;
    }

    private static string BuildProfileEmbeddingInput(CandidateProfile profile)
    {
        var sections = new List<string>(3);

        if (!string.IsNullOrWhiteSpace(profile.SemanticSummary))
        {
            sections.Add(profile.SemanticSummary.Trim());
        }

        if (profile.HardSkills.Count > 0)
        {
            sections.Add($"Hard Skills: {string.Join(", ", profile.HardSkills)}");
        }

        if (profile.PrimaryRoles.Count > 0)
        {
            sections.Add($"Primary Roles: {string.Join(", ", profile.PrimaryRoles)}");
        }

        return sections.Count > 0
            ? string.Join(Environment.NewLine, sections)
            : profile.RawCvText;
    }
}
