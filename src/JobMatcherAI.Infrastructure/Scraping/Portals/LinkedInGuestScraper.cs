using System.Globalization;
using System.Net;
using AngleSharp;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed class LinkedInGuestScraper(
    IHttpClientFactory httpClientFactory,
    ScraperResiliencePolicies resiliencePolicies,
    ILogger<LinkedInGuestScraper> logger) : IJobPortalScraper
{
    public const string HttpClientName = "LinkedInGuest";
    private const string DefaultLocation = "Argentina";
    private const int MaxDetailsPerQuery = 10;

    public PortalSource Source => PortalSource.LinkedIn;

    public async Task<IReadOnlyList<ScrapedJobDto>> ScrapeAsync(
        IReadOnlyList<string> searchQueries,
        int maxResultsPerQuery = 15,
        CancellationToken ct = default)
    {
        if (searchQueries.Count == 0 || maxResultsPerQuery <= 0)
        {
            return [];
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var results = new List<ScrapedJobDto>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rateLimited = false;

        using var browsingContext = BrowsingContext.New(Configuration.Default);

        for (var i = 0; i < searchQueries.Count && !rateLimited; i++)
        {
            ct.ThrowIfCancellationRequested();

            var query = searchQueries[i]?.Trim();
            if (string.IsNullOrWhiteSpace(query))
            {
                continue;
            }

            try
            {
                var searchUrl =
                    $"jobs-guest/jobs/api/seeMoreJobPostings/search?keywords={Uri.EscapeDataString(query)}&location={Uri.EscapeDataString(DefaultLocation)}&start=0";

                using var response = await client.GetAsync(searchUrl, ct);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    logger.LogWarning(
                        "LinkedIn devolvió 429 (TooManyRequests) en búsqueda '{Query}'. Se detiene el portal devolviendo {Count} ofertas recolectadas.",
                        query,
                        results.Count);
                    break;
                }

                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning(
                        "LinkedIn guest API devolvió HTTP {StatusCode} para la query '{Query}'.",
                        (int)response.StatusCode,
                        query);
                    continue;
                }

                var html = await response.Content.ReadAsStringAsync(ct);
                using var document = await browsingContext.OpenAsync(req => req.Content(html), ct);

                var cards = document.QuerySelectorAll(".base-search-card");
                var addedForQuery = 0;
                var detailsFetchedForQuery = 0;

                foreach (var card in cards)
                {
                    ct.ThrowIfCancellationRequested();

                    if (addedForQuery >= maxResultsPerQuery)
                    {
                        break;
                    }

                    try
                    {
                        var dto = ExtractCard(card);
                        if (dto is null || !seenUrls.Add(dto.Url))
                        {
                            continue;
                        }

                        if (!rateLimited &&
                            !string.IsNullOrWhiteSpace(dto.ExternalId) &&
                            detailsFetchedForQuery < MaxDetailsPerQuery)
                        {
                            await Task.Delay(Random.Shared.Next(1500, 3001), ct);
                            var (description, hitRateLimit) = await FetchJobDescriptionAsync(
                                client,
                                browsingContext,
                                dto.ExternalId,
                                ct);

                            detailsFetchedForQuery++;

                            if (hitRateLimit)
                            {
                                rateLimited = true;
                                logger.LogWarning(
                                    "LinkedIn devolvió 429 (TooManyRequests) al obtener detalle {ExternalId}. Se detendrá el portal tras guardar las {Count} ofertas actuales.",
                                    dto.ExternalId,
                                    results.Count + 1);
                            }
                            else if (!string.IsNullOrWhiteSpace(description))
                            {
                                dto = dto with
                                {
                                    Description = description,
                                    Modality = dto.Modality ?? InferModality($"{dto.Title} {dto.Location} {description}")
                                };
                            }
                        }

                        results.Add(dto);
                        addedForQuery++;

                        if (rateLimited)
                        {
                            break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Error al procesar una tarjeta individual de LinkedIn para '{Query}'.",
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
                logger.LogWarning(ex, "Error consultando LinkedIn para la query '{Query}'.", query);
            }

            if (!rateLimited && i < searchQueries.Count - 1)
            {
                await resiliencePolicies.DelayBetweenSearchesAsync(ct);
            }
        }

        return results;
    }

    private static ScrapedJobDto? ExtractCard(AngleSharp.Dom.IElement card)
    {
        var title = card.QuerySelector(".base-search-card__title")?.TextContent?.Trim();
        var company = card.QuerySelector(".base-search-card__subtitle")?.TextContent?.Trim();
        var rawUrl = card.QuerySelector("a.base-card__full-link")?.GetAttribute("href")?.Trim();

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        var normalizedUrl = CleanTrackingQueryParams(rawUrl);
        var location = card.QuerySelector(".job-search-card__location")?.TextContent?.Trim();
        var entityUrn = card.GetAttribute("data-entity-urn");
        var externalId = ExtractExternalId(entityUrn);

        var datetimeAttr = card.QuerySelector("time[datetime]")?.GetAttribute("datetime");
        DateTime? publishedAt = DateTime.TryParse(
            datetimeAttr,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var parsedDate)
            ? parsedDate
            : null;

        var safeCompany = string.IsNullOrWhiteSpace(company) ? "Confidencial" : company;
        var fallbackDescription = $"{title} en {safeCompany}" +
            (string.IsNullOrWhiteSpace(location) ? string.Empty : $" ({location})");

        return new ScrapedJobDto(
            ExternalId: externalId,
            Source: PortalSource.LinkedIn,
            Title: title,
            Company: safeCompany,
            Location: string.IsNullOrWhiteSpace(location) ? null : location,
            Modality: InferModality($"{title} {location}"),
            Description: fallbackDescription,
            Url: normalizedUrl,
            PublishedAt: publishedAt);
    }

    private async Task<(string? Description, bool RateLimited)> FetchJobDescriptionAsync(
        HttpClient client,
        IBrowsingContext browsingContext,
        string externalId,
        CancellationToken ct)
    {
        try
        {
            using var response = await client.GetAsync($"jobs-guest/jobs/api/jobPosting/{externalId}", ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return (null, true);
            }

            if (!response.IsSuccessStatusCode)
            {
                return (null, false);
            }

            var html = await response.Content.ReadAsStringAsync(ct);
            using var document = await browsingContext.OpenAsync(req => req.Content(html), ct);

            var markup = document.QuerySelector(".show-more-less-html__markup");
            var rawText = markup?.TextContent;
            if (string.IsNullOrWhiteSpace(rawText))
            {
                return (null, false);
            }

            var cleaned = string.Join(
                "\n",
                rawText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            return (string.IsNullOrWhiteSpace(cleaned) ? null : cleaned, false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "No se pudo obtener detalle para LinkedIn jobPosting/{ExternalId}.", externalId);
            return (null, false);
        }
    }

    private static string? ExtractExternalId(string? entityUrn)
    {
        if (string.IsNullOrWhiteSpace(entityUrn))
        {
            return null;
        }

        var lastColon = entityUrn.LastIndexOf(':');
        return lastColon >= 0 && lastColon < entityUrn.Length - 1
            ? entityUrn[(lastColon + 1)..].Trim()
            : entityUrn.Trim();
    }

    private static string CleanTrackingQueryParams(string url)
    {
        var queryIndex = url.IndexOf('?');
        return queryIndex > 0 ? url[..queryIndex] : url;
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
            text.Contains("on-site", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("onsite", StringComparison.OrdinalIgnoreCase))
        {
            return "Presencial";
        }

        return null;
    }
}
