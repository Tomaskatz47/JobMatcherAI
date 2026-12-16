using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed class BumeranPlaywrightScraper(
    PlaywrightBrowserFactory browserFactory,
    ScraperResiliencePolicies resiliencePolicies,
    ILogger<BumeranPlaywrightScraper> logger) : IJobPortalScraper
{
    private const string BaseUrl = "https://www.bumeran.com.ar";

    public PortalSource Source => PortalSource.Bumeran;

    public async Task<IReadOnlyList<ScrapedJobDto>> ScrapeAsync(
        IReadOnlyList<string> searchQueries,
        int maxResultsPerQuery = 15,
        CancellationToken ct = default)
    {
        if (searchQueries.Count == 0 || maxResultsPerQuery <= 0)
        {
            return [];
        }

        var results = new List<ScrapedJobDto>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var context = await browserFactory.CreateIsolatedContextAsync(ct);

        for (var i = 0; i < searchQueries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var query = searchQueries[i]?.Trim();
            if (string.IsNullOrWhiteSpace(query))
            {
                continue;
            }

            var slug = NaventScrapingHelper.BuildSearchSlug(query);
            if (string.IsNullOrWhiteSpace(slug))
            {
                continue;
            }

            var searchUrl = $"{BaseUrl}/empleos-busqueda-{slug}.html";

            var page = await context.NewPageAsync();
            try
            {
                logger.LogInformation("Navegando a Bumeran para query '{Query}': {Url}", query, searchUrl);

                await page.GotoAsync(searchUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 30_000
                });

                try
                {
                    await page.WaitForSelectorAsync(
                        "a[href*='/empleos/'][href$='.html']",
                        new PageWaitForSelectorOptions { Timeout = 12_000 });
                }
                catch (TimeoutException)
                {
                    logger.LogInformation(
                        "No se encontraron tarjetas de empleo visibles en Bumeran para '{Query}'.",
                        query);
                    continue;
                }

                var cards = await page.QuerySelectorAllAsync("a[href*='/empleos/'][href$='.html']");
                var addedForQuery = 0;

                foreach (var card in cards)
                {
                    ct.ThrowIfCancellationRequested();

                    if (addedForQuery >= maxResultsPerQuery)
                    {
                        break;
                    }

                    try
                    {
                        var dto = await NaventScrapingHelper.ExtractCardAsync(
                            card,
                            BaseUrl,
                            PortalSource.Bumeran);

                        if (dto is null || !seenUrls.Add(dto.Url))
                        {
                            continue;
                        }

                        results.Add(dto);
                        addedForQuery++;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Error al extraer una tarjeta individual de Bumeran para la query '{Query}'.",
                            query);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error durante el scraping de Bumeran para la query '{Query}'.", query);
            }
            finally
            {
                await page.CloseAsync();
            }

            if (i < searchQueries.Count - 1)
            {
                await resiliencePolicies.DelayBetweenSearchesAsync(ct);
            }
        }

        return results;
    }
}
