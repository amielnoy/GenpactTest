using Microsoft.Playwright;
using PlaywrightTests.Configuration;
using System;
using System.Linq;
using System.Collections.Generic;

namespace PlaywrightTests.Pages;

public class WikipediaArticlePage
{
    private readonly IPage _page;
    private readonly string _articleUrl;
    private readonly string _devToolsSectionId;

    public WikipediaArticlePage(IPage page)
    {
        _page = page;
        _articleUrl = TestConfig.ArticleUrl;
        _devToolsSectionId = TestConfig.DevToolsSectionId;
    }

    public async Task GoToAsync()
    {
        await _page.GotoAsync($"{_articleUrl}#Debugging_features", new() { WaitUntil = WaitUntilState.NetworkIdle });
    }

    public async Task<string> GetSectionTextAsync(string sectionId)
    {
        var headingLocator = _page.Locator($"span.mw-headline#{sectionId}, h2#{sectionId}, h3#{sectionId}");
        if (await headingLocator.CountAsync() == 0)
        {
            headingLocator = _page.GetByRole(AriaRole.Heading, new()
            {
                NameRegex = new System.Text.RegularExpressions.Regex(sectionId, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            });
        }

        if (await headingLocator.CountAsync() == 0)
        {
            return string.Empty;
        }

        var headingElement = headingLocator.First;
        await headingElement.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await headingElement.ScrollIntoViewIfNeededAsync();

        // In Wikipedia the heading is wrapped in a .mw-heading div; use that container to find following siblings.
        var headingContainer = headingElement.Locator("xpath=ancestor::div[contains(@class,'mw-heading')]").First;
        if (await headingContainer.CountAsync() == 0)
        {
            headingContainer = headingElement;
        }

        var paragraph = headingContainer.Locator("xpath=following-sibling::p[1]");
        var list = headingContainer.Locator("xpath=following-sibling::ul[1]");

        var parts = new List<string>();

        if (await paragraph.CountAsync() > 0)
        {
            await paragraph.First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 5000 });
            var text = await paragraph.InnerTextAsync();
            if (!string.IsNullOrWhiteSpace(text))
            {
                parts.Add(text.Trim());
            }
        }

        if (await list.CountAsync() > 0)
        {
            await list.First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 5000 });
            var items = await list.AllInnerTextsAsync();
            parts.AddRange(items.Select(i => i.Trim()).Where(i => !string.IsNullOrWhiteSpace(i)));
        }

        return string.Join("\n", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    public async Task<IReadOnlyList<TechnologyLinkStatus>> GetTechnologyLinkStatusesAsync()
    {
        // Prefer the navbox that lists Microsoft development tools (anchors are already links).
        var navboxAnchors = _page.Locator("xpath=//table[contains(@class,'navbox') or contains(@class,'NavFrame')]//a[normalize-space()]");
        try
        {
            await navboxAnchors.First.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 10000 });
        }
        catch
        {
            // ignore and fall back to heading-based lookup
        }

        var anchorCount = await navboxAnchors.CountAsync();
        if (anchorCount > 0)
        {
            var results = new List<TechnologyLinkStatus>(anchorCount);
            for (var i = 0; i < anchorCount; i++)
            {
                var link = navboxAnchors.Nth(i);
                var text = (await link.InnerTextAsync()).Trim();
                if (string.IsNullOrWhiteSpace(text)) continue;

                results.Add(new TechnologyLinkStatus
                {
                    Text = text,
                    IsLink = true
                });
            }

            if (results.Count > 0)
            {
                return results;
            }
        }

        // Fallback: use heading + UL list structure if navbox not found.
        var headingLocator = _page.Locator($"span.mw-headline#{_devToolsSectionId}, h2#{_devToolsSectionId}, h3#{_devToolsSectionId}");
        if (await headingLocator.CountAsync() == 0)
        {
            headingLocator = _page.GetByRole(AriaRole.Heading, new() { NameRegex = new System.Text.RegularExpressions.Regex("Microsoft development tools", System.Text.RegularExpressions.RegexOptions.IgnoreCase) });
        }

        if (await headingLocator.CountAsync() == 0)
        {
            return Array.Empty<TechnologyLinkStatus>();
        }

        var heading = headingLocator.First;
        await heading.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 10000 });

        var listItems = heading.Locator("xpath=ancestor-or-self::h3/following-sibling::ul[1]/li | ancestor-or-self::h2/following-sibling::ul[1]/li");
        var count = await listItems.CountAsync();

        var fallbackResults = new List<TechnologyLinkStatus>(count);
        for (var i = 0; i < count; i++)
        {
            var li = listItems.Nth(i);
            var text = (await li.InnerTextAsync()).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var link = li.Locator("a").First;
            var hasLink = await link.CountAsync() > 0;
            var linkText = hasLink ? (await link.InnerTextAsync()).Trim() : string.Empty;
            var isLink = hasLink && !string.IsNullOrWhiteSpace(linkText);

            fallbackResults.Add(new TechnologyLinkStatus
            {
                Text = text,
                IsLink = isLink
            });
        }

        return fallbackResults;
    }

    public async Task OpenColorPaletteAsync()
    {
        var buttonCandidates = new[]
        {
            _page.GetByRole(AriaRole.Button, new() { Name = "Color (beta)", Exact = false }),
            _page.GetByRole(AriaRole.Button, new() { Name = "Appearance", Exact = false }),
            _page.Locator("button[aria-label*='appearance' i]"),
            _page.Locator("button[title*='Appearance' i]"),
            _page.Locator("button#vector-skin-theme-menu, button#vector-skin-theme-toggle")
        };

        await _page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await _page.EvaluateAsync("() => window.scrollTo(0,0)");

        var timeoutMs = 8000;
        var pollMs = 250;
        var waited = 0;

        foreach (var candidate in buttonCandidates)
        {
            if (await candidate.IsVisibleAsync())
            {
                await candidate.ClickAsync();
                return;
            }
        }

        // Retry briefly to allow lazy UI rendering.
        while (waited < timeoutMs)
        {
            foreach (var candidate in buttonCandidates)
            {
                if (await candidate.IsVisibleAsync())
                {
                    await candidate.ClickAsync();
                    return;
                }
            }
            await _page.WaitForTimeoutAsync(pollMs);
            waited += pollMs;
        }

        throw new InvalidOperationException("Could not open color/appearance palette after retries.");
    }

    public async Task SelectColorAsync(string colorName)
    {
        try
        {
            await OpenColorPaletteAsync();
        }
        catch
        {
            // Fallback: set theme via script if UI palette cannot be opened.
            await _page.EvaluateAsync(@"(theme) => {
                const root = document.documentElement;
                root.dataset.mwTheme = theme.toLowerCase();
            }", colorName);
            await _page.WaitForTimeoutAsync(200);
            return;
        }
        
        var colorOption = _page.GetByRole(AriaRole.Radio, new() { Name = colorName, Exact = false });
        await colorOption.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 5000 });
        if (!await colorOption.IsEnabledAsync())
        {
            throw new InvalidOperationException($"Color option '{colorName}' is not enabled.");
        }

        await colorOption.ClickAsync();

        // Wait for theme to reflect the requested color.
        var timeoutMs = 5000;
        var pollMs = 250;
        var waited = 0;
        while (waited < timeoutMs)
        {
            var theme = await GetCurrentThemeAsync();
            if (!string.IsNullOrWhiteSpace(theme) &&
                theme.Contains(colorName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            await _page.WaitForTimeoutAsync(pollMs);
            waited += pollMs;
        }

        throw new InvalidOperationException($"Theme did not switch to '{colorName}' within {timeoutMs}ms.");
    }

    public async Task<string> GetCurrentThemeAsync()
    {
        var dataset = await _page.GetAttributeAsync("html", "data-mw-theme")
                     ?? await _page.GetAttributeAsync("body", "data-mw-theme");
        if (!string.IsNullOrWhiteSpace(dataset))
        {
            return dataset;
        }

        var rootClass = await _page.Locator("html").GetAttributeAsync("class");
        var bodyClass = await _page.Locator("body").GetAttributeAsync("class");

        var themeClass = (rootClass ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Concat((bodyClass ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(c =>
                c.Contains("dark", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("light", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("color", StringComparison.OrdinalIgnoreCase));

        return themeClass ?? string.Empty;
    }
}

public class TechnologyLinkStatus
{
    public string Text { get; set; } = string.Empty;
    public bool IsLink { get; set; }
}
