using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed partial class BumeranPlaywrightScraper(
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

            var slug = BuildSearchSlug(query);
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
                        var dto = await ExtractCardAsync(card);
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

    private static async Task<ScrapedJobDto?> ExtractCardAsync(IElementHandle card)
    {
        var href = await card.GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(href) || href.Contains("empleos-busqueda", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var absoluteUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? href
            : $"{BaseUrl}{(href.StartsWith('/') ? href : $"/{href}")}";

        var title = await TryGetTextAsync(card, "h2, h3, [data-testid='job-title']");
        var company = await TryGetTextAsync(card, "[data-testid='company-name'], span[class*='company'], h4");
        var location = await TryGetTextAsync(card, "[data-testid='job-location'], span[class*='location']");
        var modality = await TryGetTextAsync(card, "[data-testid='job-modality'], span[class*='modality']");
        var description = await TryGetTextAsync(card, "p, [data-testid='job-description']");

        var rawText = (await card.InnerTextAsync())?.Trim() ?? string.Empty;
        var lines = rawText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (string.IsNullOrWhiteSpace(title))
        {
            title = lines.FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(company))
        {
            company = lines.Count > 1 ? lines[1] : "Empresa Confidencial";
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            description = string.Join(" | ", lines);
        }

        var externalIdMatch = JobIdRegex().Match(absoluteUrl);
        var externalId = externalIdMatch.Success ? externalIdMatch.Groups[1].Value : null;

        return new ScrapedJobDto(
            ExternalId: externalId,
            Source: PortalSource.Bumeran,
            Title: title.Trim(),
            Company: company.Trim(),
            Location: string.IsNullOrWhiteSpace(location) ? null : location.Trim(),
            Modality: string.IsNullOrWhiteSpace(modality) ? null : modality.Trim(),
            Description: description.Trim(),
            Url: absoluteUrl,
            PublishedAt: null);
    }

    private static async Task<string?> TryGetTextAsync(IElementHandle root, string selector)
    {
        var element = await root.QuerySelectorAsync(selector);
        if (element is null)
        {
            return null;
        }

        var text = await element.InnerTextAsync();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string BuildSearchSlug(string query)
    {
        var decomposed = query.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        var normalized = sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        normalized = SlugInvalidCharsRegex().Replace(normalized, "-");
        normalized = MultipleHyphensRegex().Replace(normalized, "-").Trim('-');
        return normalized;
    }

    [GeneratedRegex(@"-(\d+)\.html(?:\?|$)", RegexOptions.IgnoreCase)]
    private static partial Regex JobIdRegex();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex SlugInvalidCharsRegex();

    [GeneratedRegex(@"-{2,}")]
    private static partial Regex MultipleHyphensRegex();
}
