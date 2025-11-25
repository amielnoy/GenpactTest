using Microsoft.Playwright;
using Microsoft.Playwright.MSTest;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlaywrightTests.Configuration;
using PlaywrightTests.Pages;
using PlaywrightTests.Services;
using PlaywrightTests.Utilities;

namespace PlaywrightTests.Tests;

[TestClass]
public class WikipediaTests : HeadedPageTest
{
    private MediaWikiApiClient _apiClient = null!;
    private IAPIRequestContext _apiRequest = null!;

    [TestInitialize]
    public async Task TestSetup()
    {
        AddAllureLabel("owner", "QA");
        AddAllureLabel("epic", "Wikipedia article");
        AddAllureLabel("tag", "UI");
        AddAllureLabel("tag", "Playwright");

        _apiRequest = await Playwright.APIRequest.NewContextAsync();
        _apiClient = new MediaWikiApiClient(requestContext: _apiRequest);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        if (_apiRequest != null)
        {
            await _apiRequest.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task DebuggingFeatureSectionWordCountsMatchBetweenUiAndApi()
    {
        AddAllureLabel("feature", "Debugging features");
        AddAllureLabel("story", "Compare UI vs API word counts");

        var articlePage = new WikipediaArticlePage(Page);
        await AllureStepAsync("Open article", () => articlePage.GoToAsync());

        var uiSectionText = await AllureStepAsync("Read UI section text",
            () => articlePage.GetSectionTextAsync(TestConfig.DebuggingSectionId));
        var normalizedUi = TextProcessing.Normalize(uiSectionText);
        var uiUniqueWords = TextProcessing.CountUniqueWords(normalizedUi);

        var apiSectionText = await AllureStepAsync("Fetch API section text",
            () => _apiClient.GetSectionTextAsync(TestConfig.PageTitle, TestConfig.DebuggingSectionId));
        if (string.IsNullOrWhiteSpace(apiSectionText))
        {
            Assert.Fail("MediaWiki API returned empty content; cannot compare word counts.");
        }
        var normalizedApi = TextProcessing.Normalize(apiSectionText);
        var apiUniqueWords = TextProcessing.CountUniqueWords(normalizedApi);

        await AllureStepAsync($"Assert UI/API word counts match (ui:{uiUniqueWords}, api:{apiUniqueWords})", () =>
        {
            Assert.AreEqual(uiUniqueWords, apiUniqueWords,
                $"Mismatch between UI ({uiUniqueWords}) and API ({apiUniqueWords}) unique word counts.");
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task MicrosoftDevelopmentToolsTechnologiesShouldBeLinks()
    {
        AddAllureLabel("feature", "Microsoft development tools");
        AddAllureLabel("story", "Validate technology list links");

        var articlePage = new WikipediaArticlePage(Page);
        await AllureStepAsync("Open article", () => articlePage.GoToAsync());

        var items = await AllureStepAsync("Read technology links", () => articlePage.GetTechnologyLinkStatusesAsync());
        var itemList = items.ToList();
        await AllureStepAsync($"Assert technology list not empty (count:{itemList.Count})", () =>
        {
            Assert.IsTrue(itemList.Any(), "Technology list should not be empty.");
            return Task.CompletedTask;
        });

        var missingLinks = itemList.Where(i => !i.IsLink).Select(i => i.Text).ToList();
        await AllureStepAsync($"Assert every technology is a link (missing:{missingLinks.Count})", () =>
        {
            if (missingLinks.Count > 0)
            {
                Assert.Fail("Expected every technology name to be a link, missing for: " + string.Join(", ", missingLinks));
            }
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task CanSwitchToDarkColorTheme()
    {
        AddAllureLabel("feature", "Appearance");
        AddAllureLabel("story", "Switch to dark theme");

        var articlePage = new WikipediaArticlePage(Page);
        await AllureStepAsync("Open article", () => articlePage.GoToAsync());

        await AllureStepAsync("Select dark theme", () => articlePage.SelectColorAsync(TestConfig.DarkThemeName));
        var theme = await AllureStepAsync("Read current theme", () => articlePage.GetCurrentThemeAsync());
        if (string.IsNullOrWhiteSpace(theme))
        {
            await Page.WaitForTimeoutAsync(500);
            theme = await AllureStepAsync("Retry reading current theme", () => articlePage.GetCurrentThemeAsync());
        }

        await AllureStepAsync($"Assert theme read (value:{theme})", () =>
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(theme), "Could not read current theme after selection.");
            return Task.CompletedTask;
        });

        await AllureStepAsync($"Assert theme switched to dark (value:{theme})", () =>
        {
            StringAssert.Contains(theme.ToLowerInvariant(), TestConfig.DarkThemeName.ToLowerInvariant(), "Color theme did not switch to dark.");
            return Task.CompletedTask;
        });
    }
}
