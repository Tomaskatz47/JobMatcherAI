using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed class ZonaJobsPlaywrightScraper(
    PlaywrightBrowserFactory browserFactory,
    ScraperResiliencePolicies resiliencePolicies,
    ILogger<ZonaJobsPlaywrightScraper> logger) : IJobPortalScraper
{
    private const string BaseUrl = "https://www.zonajobs.com.ar";
    private const int MaxQueriesPerRun = 5;
    private const int MaxDetailsPerQuery = 8;

    public PortalSource Source => PortalSource.ZonaJobs;

    public async Task<IReadOnlyList<ScrapedJobDto>> ScrapeAsync(
        IReadOnlyList<string> searchQueries,
        int maxResultsPerQuery = 15,
        CancellationToken ct = default)
    {
        if (searchQueries.Count == 0 || maxResultsPerQuery <= 0)
        {
            return [];
        }

        var queries = searchQueries
            .Where(q => !string.IsNullOrWhiteSpace(q))
            .Select(q => q.Trim())
            .Take(MaxQueriesPerRun)
            .ToList();

        if (queries.Count == 0)
        {
            return [];
        }

        var results = new List<ScrapedJobDto>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var context = await browserFactory.CreateIsolatedContextAsync(ct);

        for (var i = 0; i < queries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var query = queries[i];
            var slug = NaventScrapingHelper.BuildSearchSlug(query);
            if (string.IsNullOrWhiteSpace(slug))
            {
                continue;
            }

            var searchUrl = $"{BaseUrl}/empleos-busqueda-{slug}.html";
            var page = await context.NewPageAsync();

            try
            {
                logger.LogInformation("Navegando a ZonaJobs para query '{Query}': {Url}", query, searchUrl);

                await page.GotoAsync(searchUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 30_000
                });

                try
                {
                    await page.WaitForSelectorAsync(
                        "a[href*='/empleos/'][href$='.html']",
                        new PageWaitForSelectorOptions { Timeout = 15_000 });
                }
                catch (TimeoutException)
                {
                    logger.LogInformation(
                        "No se encontraron tarjetas de empleo visibles en ZonaJobs para '{Query}'.",
                        query);
                    continue;
                }

                var cards = await page.QuerySelectorAllAsync("a[href*='/empleos/'][href$='.html']");
                var queryCandidates = new List<ScrapedJobDto>();

                foreach (var card in cards)
                {
                    ct.ThrowIfCancellationRequested();

                    if (queryCandidates.Count >= maxResultsPerQuery)
                    {
                        break;
                    }

                    try
                    {
                        var dto = await NaventScrapingHelper.ExtractCardAsync(
                            card,
                            BaseUrl,
                            PortalSource.ZonaJobs,
                            stripQueryParams: true);

                        if (dto is null || !seenUrls.Add(dto.Url))
                        {
                            continue;
                        }

                        queryCandidates.Add(dto);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Error al extraer una tarjeta individual de ZonaJobs para la query '{Query}'.",
                            query);
                    }
                }

                var detailsToFetch = Math.Min(queryCandidates.Count, MaxDetailsPerQuery);
                for (var idx = 0; idx < detailsToFetch; idx++)
                {
                    ct.ThrowIfCancellationRequested();
                    var candidate = queryCandidates[idx];

                    try
                    {
                        var detailDescription = await TryFetchJobDetailAsync(context, candidate.Url, ct);
                        if (!string.IsNullOrWhiteSpace(detailDescription))
                        {
                            queryCandidates[idx] = candidate with
                            {
                                Description = detailDescription,
                                Modality = candidate.Modality
                                    ?? NaventScrapingHelper.InferModality($"{candidate.Title} {candidate.Location} {detailDescription}")
                            };
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogDebug(
                            ex,
                            "No se pudo obtener detalle de ZonaJobs para '{Url}'. Se conserva resumen de tarjeta.",
                            candidate.Url);
                    }
                }

                results.AddRange(queryCandidates);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error durante el scraping de ZonaJobs para la query '{Query}'.", query);
            }
            finally
            {
                await page.CloseAsync();
            }

            if (i < queries.Count - 1)
            {
                await resiliencePolicies.DelayBetweenSearchesAsync(ct);
            }
        }

        return results;
    }

    private static async Task<string?> TryFetchJobDetailAsync(
        IBrowserContext context,
        string url,
        CancellationToken ct)
    {
        var detailPage = await context.NewPageAsync();
        try
        {
            await detailPage.GotoAsync(url, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 15_000
            });

            var descriptionElement = await detailPage.QuerySelectorAsync(
                "[data-testid='job-description'], #ficha-aviso, div[class*='description' i], section[class*='description' i]");

            if (descriptionElement is null)
            {
                return null;
            }

            var text = await descriptionElement.InnerTextAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            return string.Join(
                "\n",
                text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        finally
        {
            ct.ThrowIfCancellationRequested();
            await detailPage.CloseAsync();
        }
    }
}
