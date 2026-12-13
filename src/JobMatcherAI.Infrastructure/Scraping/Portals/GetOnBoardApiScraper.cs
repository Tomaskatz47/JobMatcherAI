using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using AngleSharp.Html.Parser;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using JobMatcherAI.Infrastructure.Scraping.Common;
using Microsoft.Extensions.Logging;

namespace JobMatcherAI.Infrastructure.Scraping.Portals;

public sealed class GetOnBoardApiScraper(
    IHttpClientFactory httpClientFactory,
    ScraperResiliencePolicies resiliencePolicies,
    ILogger<GetOnBoardApiScraper> logger) : IJobPortalScraper
{
    public const string HttpClientName = "GetOnBoard";

    private static readonly HtmlParser HtmlParser = new();

    public PortalSource Source => PortalSource.GetOnBoard;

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
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < searchQueries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var query = searchQueries[i]?.Trim();
            if (string.IsNullOrWhiteSpace(query))
            {
                continue;
            }

            try
            {
                var perPage = Math.Clamp(maxResultsPerQuery, 1, 100);
                var endpoint = $"api/v0/search/jobs?query={Uri.EscapeDataString(query)}&per_page={perPage}&page=1&expand=[\"company\"]";

                using var response = await client.GetAsync(endpoint, ct);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning(
                        "GetOnBoard API devolvió código {StatusCode} para la query '{Query}'.",
                        (int)response.StatusCode,
                        query);
                    continue;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

                if (!json.RootElement.TryGetProperty("data", out var dataElement) ||
                    dataElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var item in dataElement.EnumerateArray())
                {
                    try
                    {
                        var dto = MapJobElement(item);
                        if (dto is null)
                        {
                            continue;
                        }

                        var dedupKey = dto.ExternalId ?? dto.Url;
                        if (seenKeys.Add(dedupKey))
                        {
                            results.Add(dto);
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Error al mapear una vacante individual de GetOnBoard.");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error consultando GetOnBoard API para la query '{Query}'.", query);
            }

            if (i < searchQueries.Count - 1)
            {
                await resiliencePolicies.DelayBetweenSearchesAsync(ct);
            }
        }

        return results;
    }

    private static ScrapedJobDto? MapJobElement(JsonElement item)
    {
        var externalId = GetOptionalString(item, "id");

        if (!item.TryGetProperty("attributes", out var attrs) ||
            attrs.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var title = GetOptionalString(attrs, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var url = item.TryGetProperty("links", out var links)
            ? GetOptionalString(links, "public_url")
            : null;

        if (string.IsNullOrWhiteSpace(url))
        {
            if (string.IsNullOrWhiteSpace(externalId))
            {
                return null;
            }

            url = $"https://www.getonbrd.com/jobs/{externalId}";
        }

        var company = ExtractCompanyName(attrs);
        var location = ExtractLocation(attrs);
        var modality = ExtractModality(attrs);
        var description = ExtractDescription(attrs);
        var publishedAt = ExtractPublishedAt(attrs);

        return new ScrapedJobDto(
            ExternalId: externalId,
            Source: PortalSource.GetOnBoard,
            Title: title.Trim(),
            Company: company,
            Location: location,
            Modality: modality,
            Description: description,
            Url: url.Trim(),
            PublishedAt: publishedAt);
    }

    private static string ExtractCompanyName(JsonElement attrs)
    {
        if (attrs.TryGetProperty("company", out var companyProp))
        {
            if (companyProp.ValueKind == JsonValueKind.String)
            {
                var name = companyProp.GetString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }
            }
            else if (companyProp.ValueKind == JsonValueKind.Object &&
                     companyProp.TryGetProperty("data", out var dataProp) &&
                     dataProp.ValueKind == JsonValueKind.Object)
            {
                if (dataProp.TryGetProperty("attributes", out var compAttrs))
                {
                    var name = GetOptionalString(compAttrs, "name");
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        return name.Trim();
                    }
                }

                var idFallback = GetOptionalString(dataProp, "id");
                if (!string.IsNullOrWhiteSpace(idFallback))
                {
                    return idFallback.Trim();
                }
            }
        }

        return "Empresa en GetOnBoard";
    }

    private static string? ExtractLocation(JsonElement attrs)
    {
        var city = GetOptionalString(attrs, "city");
        var country = GetOptionalString(attrs, "country");

        if (!string.IsNullOrWhiteSpace(city) && !string.IsNullOrWhiteSpace(country))
        {
            return $"{city.Trim()}, {country.Trim()}";
        }

        if (!string.IsNullOrWhiteSpace(country))
        {
            return country.Trim();
        }

        if (attrs.TryGetProperty("countries", out var countries) &&
            countries.ValueKind == JsonValueKind.Array)
        {
            var list = countries.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()?.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            if (list.Count > 0)
            {
                return string.Join(", ", list);
            }
        }

        return null;
    }

    private static string? ExtractModality(JsonElement attrs)
    {
        var remoteModality = GetOptionalString(attrs, "remote_modality");
        if (!string.IsNullOrWhiteSpace(remoteModality))
        {
            return remoteModality.Trim();
        }

        if (attrs.TryGetProperty("remote", out var remoteProp) &&
            remoteProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return remoteProp.GetBoolean() ? "Remoto" : "Presencial";
        }

        return null;
    }

    private static string ExtractDescription(JsonElement attrs)
    {
        var parts = new List<string>(4);

        AppendHtmlField(parts, attrs, "description", null);
        AppendHtmlField(parts, attrs, "functions", "Funciones");
        AppendHtmlField(parts, attrs, "desirable", "Deseable");
        AppendHtmlField(parts, attrs, "benefits", "Beneficios");

        return parts.Count > 0
            ? string.Join("\n\n", parts)
            : string.Empty;
    }

    private static void AppendHtmlField(
        List<string> parts,
        JsonElement attrs,
        string propertyName,
        string? sectionHeader)
    {
        var raw = GetOptionalString(attrs, propertyName);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var plainText = StripHtml(raw);
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return;
        }

        parts.Add(string.IsNullOrWhiteSpace(sectionHeader)
            ? plainText
            : $"{sectionHeader}:\n{plainText}");
    }

    private static string StripHtml(string html)
    {
        var document = HtmlParser.ParseDocument(html);
        var text = document.Body?.TextContent ?? html;
        return string.Join(
            "\n",
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static DateTime? ExtractPublishedAt(JsonElement attrs)
    {
        if (!attrs.TryGetProperty("published_at", out var prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var unixSeconds))
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
        }

        if (prop.ValueKind == JsonValueKind.String &&
            DateTime.TryParse(
                prop.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(propertyName, out var prop) &&
            prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }
}
