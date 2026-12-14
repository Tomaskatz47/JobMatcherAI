using System.Diagnostics;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Application.Features.JobScraping;
using JobMatcherAI.Domain.Entities;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using JobMatcherAI.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.Scraping;

public sealed class JobScrapingOrchestrator(
    IApplicationDbContext dbContext,
    IEnumerable<IJobPortalScraper> scrapers,
    ScraperResiliencePolicies resiliencePolicies,
    IScrapingProgressNotifier progressNotifier,
    IEmbeddingService embeddingService,
    ILogger<JobScrapingOrchestrator> logger) : IJobScrapingOrchestrator
{
    public async Task RunScrapingPipelineAsync(
        Guid candidateProfileId,
        IReadOnlyList<PortalSource> selectedPortals,
        CancellationToken ct = default)
    {
        if (selectedPortals.Count == 0)
        {
            logger.LogInformation("No se seleccionaron portales para scraping.");
            return;
        }

        var profile = await dbContext.CandidateProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == candidateProfileId, ct)
            ?? throw new InvalidOperationException(
                $"No se encontró el CandidateProfile con Id '{candidateProfileId}'.");

        if (profile.SearchQueries.Count == 0)
        {
            logger.LogWarning(
                "El perfil '{ProfileId}' no posee SearchQueries para ejecutar scraping.",
                candidateProfileId);
            return;
        }

        var selectedSet = selectedPortals.ToHashSet();
        var activeScrapers = scrapers
            .Where(s => selectedSet.Contains(s.Source))
            .ToList();

        if (activeScrapers.Count == 0)
        {
            logger.LogWarning(
                "Ninguno de los portales seleccionados ({Portals}) tiene un scraper registrado.",
                string.Join(", ", selectedPortals));
            return;
        }

        var scrapeTasks = activeScrapers.Select(scraper =>
            ExecuteScraperSafelyAsync(candidateProfileId, scraper, profile.SearchQueries, ct));

        var scraperBatches = await Task.WhenAll(scrapeTasks);
        var allScrapedJobs = scraperBatches.SelectMany(batch => batch).ToList();

        if (allScrapedJobs.Count == 0)
        {
            logger.LogInformation("El scraping finalizó sin nuevas vacantes extraídas.");
            return;
        }

        var candidatesByHash = new Dictionary<string, (ScrapedJobDto Dto, string Hash)>(
            StringComparer.Ordinal);

        foreach (var dto in allScrapedJobs)
        {
            var hash = JobPosting.ComputeHash(dto.Company, dto.Title, dto.Location);
            candidatesByHash.TryAdd(hash, (dto, hash));
        }

        var candidateHashes = candidatesByHash.Keys.ToList();
        var existingHashes = await dbContext.JobPostings
            .AsNoTracking()
            .Where(j => candidateHashes.Contains(j.ContentHash))
            .Select(j => j.ContentHash)
            .ToHashSetAsync(StringComparer.Ordinal, ct);

        var now = DateTime.UtcNow;
        var newPostings = new List<JobPosting>();

        foreach (var (hash, entry) in candidatesByHash)
        {
            var dto = entry.Dto;
            if (existingHashes.Contains(hash))
            {
                JobMatcherDiagnostics.JobsScrapedCounter.Add(
                    1,
                    new KeyValuePair<string, object?>("portal", dto.Source.ToString()),
                    new KeyValuePair<string, object?>("status", "duplicate"));
                continue;
            }

            newPostings.Add(new JobPosting
            {
                Id = Guid.NewGuid(),
                ExternalId = dto.ExternalId,
                ContentHash = hash,
                Source = dto.Source,
                Title = dto.Title,
                Company = dto.Company,
                Location = dto.Location,
                Country = JobPosting.NormalizeCountry(dto.Location, dto.Source),
                Modality = dto.Modality,
                Description = dto.Description,
                Url = dto.Url.Length > 1000 ? dto.Url[..1000] : dto.Url,
                PublishedAt = dto.PublishedAt,
                ScrapedAt = now,
                Status = ApplicationStatus.New
            });
        }

        if (newPostings.Count == 0)
        {
            logger.LogInformation(
                "Las {Total} vacantes extraídas ya existían en la base de datos.",
                candidatesByHash.Count);

            await progressNotifier.NotifyProgressAsync(
                candidateProfileId,
                "Deduplicación",
                $"{candidatesByHash.Count} ofertas únicas encontradas; todas ya existían, 0 nuevas guardadas.",
                0,
                ct);
            return;
        }

        await GenerateJobEmbeddingsAsync(candidateProfileId, newPostings, ct);

        dbContext.JobPostings.AddRange(newPostings);
        await dbContext.SaveChangesAsync(ct);

        foreach (var posting in newPostings)
        {
            JobMatcherDiagnostics.JobsScrapedCounter.Add(
                1,
                new KeyValuePair<string, object?>("portal", posting.Source.ToString()),
                new KeyValuePair<string, object?>("status", "new"));
        }

        await progressNotifier.NotifyProgressAsync(
            candidateProfileId,
            "Deduplicación",
            $"{candidatesByHash.Count} ofertas únicas: {candidatesByHash.Count - newPostings.Count} duplicadas descartadas, {newPostings.Count} nuevas guardadas.",
            newPostings.Count,
            ct);

        logger.LogInformation(
            "Pipeline de scraping completado: {NewCount} vacantes nuevas guardadas ({DuplicateCount} duplicadas omitidas).",
            newPostings.Count,
            candidatesByHash.Count - newPostings.Count);
    }

    private async Task GenerateJobEmbeddingsAsync(
        Guid candidateProfileId,
        List<JobPosting> postings,
        CancellationToken ct)
    {
        await progressNotifier.NotifyProgressAsync(
            candidateProfileId,
            "Embeddings",
            $"Generando embeddings vectoriales para {postings.Count} vacante(s) nueva(s)...",
            0,
            ct);

        using var gate = new SemaphoreSlim(3, 3);
        var tasks = postings.Select(async job =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var rawText = $"{job.Title} | {job.Company} | {job.Description}";
                var embeddingInput = rawText.Length > 6000 ? rawText[..6000] : rawText;
                job.Embedding = await embeddingService.GenerateEmbeddingAsync(embeddingInput, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "No se pudo generar el embedding para la vacante '{Title}' ({Company}). Se guardará sin embedding.",
                    job.Title,
                    job.Company);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    private async Task<IReadOnlyList<ScrapedJobDto>> ExecuteScraperSafelyAsync(
        Guid candidateProfileId,
        IJobPortalScraper scraper,
        IReadOnlyList<string> searchQueries,
        CancellationToken ct)
    {
        var portalName = scraper.Source.ToString();
        using var activity = JobMatcherDiagnostics.PipelineActivitySource.StartActivity($"Scrape.{portalName}");
        activity?.SetTag("portal", portalName);
        activity?.SetTag("queries.count", searchQueries.Count);

        try
        {
            await progressNotifier.NotifyProgressAsync(
                candidateProfileId,
                portalName,
                $"Buscando ofertas en {portalName}...",
                0,
                ct);

            var jobs = await resiliencePolicies.ExecuteWithPortalConcurrencyLimitAsync(
                token => scraper.ScrapeAsync(searchQueries, maxResultsPerQuery: 15, token),
                ct);

            activity?.SetTag("jobs.extracted", jobs.Count);

            await progressNotifier.NotifyProgressAsync(
                candidateProfileId,
                portalName,
                $"Finalizó {portalName}: {jobs.Count} ofertas extraídas.",
                jobs.Count,
                ct);

            return jobs;
        }
        catch (OperationCanceledException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
            throw;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogError(
                ex,
                "Fallo al ejecutar el scraper del portal '{Portal}'. Se continúa con los demás portales.",
                scraper.Source);

            await progressNotifier.NotifyProgressAsync(
                candidateProfileId,
                portalName,
                $"Error en {portalName}: {ex.Message}",
                0,
                ct);

            return [];
        }
    }
}
