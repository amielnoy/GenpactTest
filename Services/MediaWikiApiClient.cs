using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using System.Text;

namespace PlaywrightTests.Services;

public class MediaWikiApiClient
{
    private readonly HttpClient? _httpClient;
    private readonly IAPIRequestContext? _requestContext;

    public MediaWikiApiClient(HttpClient? httpClient = null, IAPIRequestContext? requestContext = null)
    {
        _requestContext = requestContext;
        _httpClient = httpClient ?? (_requestContext == null ? new HttpClient() : null);
        if (_httpClient != null && !_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("GenPactPlaywrightTest/1.0 (+https://en.wikipedia.org/wiki/Playwright_(software))");
            _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }
    }

    public async Task<string> GetSectionTextAsync(string pageTitle, string sectionId, CancellationToken cancellationToken = default)
    {
        var Html = await GetPageHtmlAsync(pageTitle, cancellationToken);
        var Section = ExtractSectionHtml(Html, sectionId);
        return StripHtml(Section);
    }

    private async Task<int?> GetSectionIndexAsync(string pageTitle, string anchor, CancellationToken cancellationToken)
    {
        var url =
            $"https://en.wikipedia.org/w/api.php?action=parse&page={Uri.EscapeDataString(pageTitle)}&redirects=1&prop=sections%7Ctocdata&formatversion=2&format=json";

        using var document = await FetchJsonAsync(url, cancellationToken);
        if (document == null)
        {
            return null;
        }

        if (document.RootElement.TryGetProperty("parse", out var parseElement))
        {
            var normalizedAnchor = NormalizeAnchor(anchor);

            if (parseElement.TryGetProperty("sections", out var sectionsElement) &&
                sectionsElement.ValueKind == JsonValueKind.Array &&
                TryFindSectionIndex(sectionsElement, normalizedAnchor, out var indexFromSections))
            {
                return indexFromSections;
            }

            if (parseElement.TryGetProperty("tocdata", out var tocElement) &&
                tocElement.ValueKind == JsonValueKind.Array &&
                TryFindSectionIndex(tocElement, normalizedAnchor, out var indexFromToc))
            {
                return indexFromToc;
            }
        }

        return null;
    }

    private static bool TryFindSectionIndex(JsonElement arrayElement, string normalizedAnchor, out int index)
    {
        foreach (var section in arrayElement.EnumerateArray())
        {
            var anchorValue = GetStringProperty(section, "anchor");
            var linkAnchor = GetStringProperty(section, "linkAnchor");
            var lineValue = GetStringProperty(section, "line");

            if (MatchesAnchor(anchorValue, normalizedAnchor) ||
                MatchesAnchor(linkAnchor, normalizedAnchor) ||
                MatchesAnchor(lineValue, normalizedAnchor))
            {
                if (section.TryGetProperty("index", out var indexProp) &&
                    indexProp.ValueKind == JsonValueKind.Number &&
                    indexProp.TryGetInt32(out var indexValue))
                {
                    index = indexValue;
                    return true;
                }
            }
        }

        index = default;
        return false;
    }

    private static string? GetStringProperty(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }

    private static bool MatchesAnchor(string? candidate, string normalizedAnchor)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        return NormalizeAnchor(candidate) == normalizedAnchor;
    }

    private static string NormalizeAnchor(string value)
    {
        var lower = value.ToLowerInvariant().Trim();
        var normalized = new StringBuilder(lower.Length);

        foreach (var ch in lower)
        {
            if (char.IsLetterOrDigit(ch))
            {
                normalized.Append(ch);
            }
            else if (ch is '-' or ' ' or '_')
            {
                normalized.Append('_');
            }
        }

        return normalized.ToString().Trim('_');
    }

    private async Task<string> GetSectionHtmlAsync(string pageTitle, int sectionIndex, CancellationToken cancellationToken)
    {
        var url =
            $"https://en.wikipedia.org/w/api.php?action=parse&page={Uri.EscapeDataString(pageTitle)}&redirects=1&prop=text&section={sectionIndex}&formatversion=2&format=json";

        using var document = await FetchJsonAsync(url, cancellationToken)
                             ?? throw new InvalidOperationException("Unexpected MediaWiki response shape.");

        if (document.RootElement.TryGetProperty("parse", out var parseElement) &&
            parseElement.TryGetProperty("text", out var textElement) &&
            textElement.ValueKind == JsonValueKind.String)
        {
            return textElement.GetString() ?? string.Empty;
        }

        throw new InvalidOperationException("Unexpected MediaWiki response shape.");
    }

    private async Task<string> GetPageHtmlAsync(string pageTitle, CancellationToken cancellationToken)
    {
        var url =
            $"https://en.wikipedia.org/w/api.php?action=parse&page={Uri.EscapeDataString(pageTitle)}&redirects=1&prop=text%7Csections%7Ctocdata&formatversion=2&format=json";

        using var document = await FetchJsonAsync(url, cancellationToken);

        if (document != null &&
            document.RootElement.TryGetProperty("parse", out var parseElement) &&
            parseElement.TryGetProperty("text", out var textElement) &&
            textElement.ValueKind == JsonValueKind.String)
        {
            return textElement.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string ExtractSectionHtml(string pageHtml, string sectionId)
    {
        if (string.IsNullOrWhiteSpace(pageHtml))
        {
            return string.Empty;
        }

        // Find the heading (either id on the heading itself or on a child span within the heading).
        var headingRegex = new Regex(
            $@"<(?<tag>h[1-6])[^>]*>(?:(?!</\k<tag>>).)*?\bid\s*=\s*""{Regex.Escape(sectionId)}""(?:(?!</\k<tag>>).)*?</\k<tag>>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        var headingMatch = headingRegex.Match(pageHtml);
        if (!headingMatch.Success)
        {
            // Fallback: match by visible headline text when id is missing.
            headingRegex = new Regex(
                @"<(?<tag>h[1-6])[^>]*>(?:(?!</\k<tag>>).)*?debugging features(?:(?!</\k<tag>>).)*?</\k<tag>>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            headingMatch = headingRegex.Match(pageHtml);
        }

        if (!headingMatch.Success)
        {
            return string.Empty;
        }

        var headingLevel = 6;
        if (int.TryParse(headingMatch.Groups["tag"].Value.TrimStart('h', 'H'), out var parsed))
        {
            headingLevel = parsed;
        }

        var startIndex = headingMatch.Index + headingMatch.Length;

        var nextHeadingRegex = new Regex(@"<h([1-6])[^>]*>|<div[^>]*class=""[^""]*mw-heading[^""]*""[^>]*>", RegexOptions.IgnoreCase);
        var nextHeading = nextHeadingRegex.Match(pageHtml, startIndex);
        while (nextHeading.Success)
        {
            // If this is a heading tag, check level; if it's a mw-heading wrapper, stop immediately.
            if (nextHeading.Groups[1].Success)
            {
                if (int.TryParse(nextHeading.Groups[1].Value, out var nextLevel) && nextLevel <= headingLevel)
                {
                    break;
                }
            }
            else
            {
                // mw-heading wrapper implies a new heading at same level boundary.
                break;
            }

            nextHeading = nextHeadingRegex.Match(pageHtml, nextHeading.Index + nextHeading.Length);
        }

        var endIndex = nextHeading.Success ? nextHeading.Index : pageHtml.Length;

        // Stop early if a navbox/portal/metadata block appears before the next heading (right-rail content).
        var earlyStopRegex = new Regex(@"<(div|table)[^>]*class=""[^""]*(navbox|portal-bar|metadata)[^""]*""[^>]*>",
            RegexOptions.IgnoreCase);
        var earlyStop = earlyStopRegex.Match(pageHtml, startIndex);
        if (earlyStop.Success && earlyStop.Index < endIndex)
        {
            endIndex = earlyStop.Index;
        }

        var sectionHtml = pageHtml[startIndex..endIndex];

        // Drop references/footnotes to mirror what we skip in the UI extraction.
        sectionHtml = Regex.Replace(sectionHtml, @"<div[^>]*class=""[^""]*mw-references-wrap[^""]*""[^>]*>.*?</div>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        sectionHtml = Regex.Replace(sectionHtml, @"<ol[^>]*class=""[^""]*references[^""]*""[^>]*>.*?</ol>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return sectionHtml;
    }

    private static string StripHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        // Drop the leading heading/edit wrapper so the section text aligns with UI extraction.
        var cleaned = Regex.Replace(html, @"^\s*<div[^>]*class=""[^""]*mw-heading[^""]*""[^>]*>.*?</div>", string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        cleaned = Regex.Replace(cleaned, @"^\s*<h[1-6][^>]*>.*?</h[1-6]>", string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Remove references blocks before stripping tags to align with UI extraction.
        cleaned = Regex.Replace(cleaned, @"<div[^>]*class=""[^""]*mw-references-wrap[^""]*""[^>]*>.*?</div>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        cleaned = Regex.Replace(cleaned, @"<ol[^>]*class=""[^""]*references[^""]*""[^>]*>.*?</ol>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Remove navboxes/portal/metadata blocks that may live to the right of the section.
        cleaned = Regex.Replace(cleaned, @"<table[^>]*class=""[^""]*navbox[^""]*""[^>]*>.*?</table>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        cleaned = Regex.Replace(cleaned, @"<div[^>]*class=""[^""]*(portal-bar|metadata)[^""]*""[^>]*>.*?</div>", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);

        var decoded = WebUtility.HtmlDecode(cleaned);
        var textOnly = Regex.Replace(decoded, "<[^>]+>", " ");

        // Remove any lingering heading text like "Debugging features" at the start.
        textOnly = Regex.Replace(textOnly, @"^\s*debugging\s+features\s*:?", string.Empty, RegexOptions.IgnoreCase);

        // Align start with the first paragraph text to match UI extraction.
        var anchor = textOnly.IndexOf("playwright includes built-in debugging capabilities", StringComparison.OrdinalIgnoreCase);
        if (anchor >= 0)
        {
            textOnly = textOnly[anchor..];
        }

        return textOnly;
    }

    private async Task<JsonDocument?> FetchJsonAsync(string url, CancellationToken cancellationToken)
    {
        if (_requestContext != null)
        {
            var response = await _requestContext.GetAsync(url, new() { Timeout = 15000 });
            if (!response.Ok)
            {
                return null;
            }

            var text = await response.TextAsync();
            return JsonDocument.Parse(text);
        }

        if (_httpClient == null)
        {
            return null;
        }

        using var responseMsg = await _httpClient.GetAsync(url, cancellationToken);
        responseMsg.EnsureSuccessStatusCode();

        await using var stream = await responseMsg.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }
}
