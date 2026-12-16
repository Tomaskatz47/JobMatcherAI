using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed partial class ZonaJobsPlaywrightScraper(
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
            var slug = BuildSearchSlug(query);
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
                        var dto = await ExtractCardAsync(card);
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
                                Modality = candidate.Modality ?? InferModality($"{candidate.Title} {candidate.Location} {detailDescription}")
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

    private static async Task<ScrapedJobDto?> ExtractCardAsync(IElementHandle card)
    {
        var href = await card.GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(href) || href.Contains("empleos-busqueda", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var absoluteUrl = NormalizeUrl(href);

        var title = await TryGetFirstValidTextAsync(
            card,
            "h2, h3, [data-testid='job-title'], [class*='title' i]",
            text => !IsMetadataBadgeLine(text));

        var rawText = (await card.InnerTextAsync())?.Trim() ?? string.Empty;
        var lines = rawText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var contentLines = lines
            .Where(line => !IsMetadataBadgeLine(line))
            .ToList();

        if (string.IsNullOrWhiteSpace(title))
        {
            title = contentLines.FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var company = await TryGetFirstValidTextAsync(
            card,
            "[data-testid='company-name'], [class*='company' i], span[class*='empresa' i], h4",
            text => !IsMetadataBadgeLine(text)
                    && !text.Equals(title, StringComparison.OrdinalIgnoreCase));

        var location = await TryGetFirstValidTextAsync(
            card,
            "[data-testid='job-location'], span[class*='location' i], [class*='location' i]",
            text => !IsMetadataBadgeLine(text)
                    && !text.Equals(title, StringComparison.OrdinalIgnoreCase));

        var modality = await TryGetFirstValidTextAsync(
            card,
            "[data-testid='job-modality'], span[class*='modality' i], [class*='modality' i]",
            text => !IsMetadataBadgeLine(text));

        var description = await TryGetFirstValidTextAsync(
            card,
            "p, [data-testid='job-description']",
            text => !IsMetadataBadgeLine(text)
                    && !text.Equals(title, StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(company))
        {
            var fallbackCompany = contentLines.FirstOrDefault(line =>
                !line.Equals(title, StringComparison.OrdinalIgnoreCase)
                && (location is null || !line.Equals(location, StringComparison.OrdinalIgnoreCase))
                && (modality is null || !line.Equals(modality, StringComparison.OrdinalIgnoreCase)));

            company = string.IsNullOrWhiteSpace(fallbackCompany)
                ? "Confidencial"
                : fallbackCompany;
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            description = string.Join(" | ", contentLines);
        }

        var externalIdMatch = JobIdRegex().Match(absoluteUrl);
        var externalId = externalIdMatch.Success ? externalIdMatch.Groups[1].Value : null;

        return new ScrapedJobDto(
            ExternalId: externalId,
            Source: PortalSource.ZonaJobs,
            Title: title.Trim(),
            Company: company.Trim(),
            Location: string.IsNullOrWhiteSpace(location) ? null : location.Trim(),
            Modality: string.IsNullOrWhiteSpace(modality)
                ? InferModality($"{title} {location} {description}")
                : modality.Trim(),
            Description: description.Trim(),
            Url: absoluteUrl,
            PublishedAt: null);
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

    private static string NormalizeUrl(string href)
    {
        var absolute = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? href
            : $"{BaseUrl}{(href.StartsWith('/') ? href : $"/{href}")}";

        var queryIndex = absolute.IndexOf('?');
        return queryIndex > 0 ? absolute[..queryIndex] : absolute;
    }

    private static async Task<string?> TryGetFirstValidTextAsync(
        IElementHandle root,
        string selector,
        Func<string, bool> predicate)
    {
        var elements = await root.QuerySelectorAllAsync(selector);
        foreach (var element in elements)
        {
            var text = await element.InnerTextAsync();
            var trimmed = text?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) && predicate(trimmed))
            {
                return trimmed;
            }
        }

        return null;
    }

    private static bool IsMetadataBadgeLine(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length == 0 || MetadataBadgeRegex().IsMatch(trimmed);
    }

    private static string? InferModality(string text)
    {
        if (text.Contains("remoto", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("remote", StringComparison.OrdinalIgnoreCase))
        {
            return "Remoto";
        }

        if (text.Contains("híbrido", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("hibrido", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("hybrid", StringComparison.OrdinalIgnoreCase))
        {
            return "Híbrido";
        }

        if (text.Contains("presencial", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("on-site", StringComparison.OrdinalIgnoreCase))
        {
            return "Presencial";
        }

        return null;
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

    [GeneratedRegex(
        @"^(?:publicado|actualizado|hace\s+\d+|hoy|ayer|nuevo|nueva|destacado|postulaci[oó]n\s+r[aá]pida|multiples?\s+vacantes)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex MetadataBadgeRegex();
}
