using Microsoft.Extensions.Configuration;

namespace PlaywrightTests.Configuration;

public static class TestConfig
{
    private static readonly Lazy<IConfigurationRoot> LazyConfiguration = new(BuildConfiguration);

    private static IConfigurationRoot Configuration => LazyConfiguration.Value;

    public static string ArticleUrl => GetRequired("Wikipedia:ArticleUrl");
    public static string PageTitle => GetRequired("Wikipedia:PageTitle");
    public static string DebuggingSectionId => GetRequired("Wikipedia:DebuggingSectionId");
    public static string DevToolsSectionId => GetRequired("Wikipedia:DevToolsSectionId");
    public static string DarkThemeName => GetRequired("Wikipedia:DarkThemeName");

    private static IConfigurationRoot BuildConfiguration()
    {
        // Use AppContext.BaseDirectory so Test Explorer/debug runs that execute from bin folder can resolve appsettings.json.
        var basePath = AppContext.BaseDirectory;
        return new ConfigurationBuilder()
            .SetBasePath(basePath)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .Build();
    }

    private static string GetRequired(string key)
    {
        var value = Configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Missing configuration value for '{key}'.");
        }

        return value;
    }
}
