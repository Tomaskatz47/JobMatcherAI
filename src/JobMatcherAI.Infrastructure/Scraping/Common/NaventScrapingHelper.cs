using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JobMatcherAI.Application.Common.Interfaces;
using JobMatcherAI.Domain.Enums;
using Microsoft.Playwright;

namespace JobMatcherAI.Infrastructure.Scraping.Common;

internal static partial class NaventScrapingHelper
{
    public static async Task<ScrapedJobDto?> ExtractCardAsync(
        IElementHandle card,
        string baseUrl,
        PortalSource source,
        bool stripQueryParams = false)
    {
        var href = await card.GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(href) || href.Contains("empleos-busqueda", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var absoluteUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? href
            : $"{baseUrl}{(href.StartsWith('/') ? href : $"/{href}")}";

        if (stripQueryParams)
        {
            var queryIndex = absoluteUrl.IndexOf('?');
            if (queryIndex > 0)
            {
                absoluteUrl = absoluteUrl[..queryIndex];
            }
        }

        var title = await TryGetFirstValidTextAsync(
            card,
            "h2, h3, [data-testid='job-title'], [class*='title' i]",
            text => !IsMetadataBadgeLine(text));

        var rawText = (await card.InnerTextAsync())?.Trim() ?? string.Empty;
        var contentLines = rawText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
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
            Source: source,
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

    public static string BuildSearchSlug(string query)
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
        return MultipleHyphensRegex().Replace(normalized, "-").Trim('-');
    }

    public static string? InferModality(string text)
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
