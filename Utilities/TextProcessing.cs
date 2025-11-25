using System.Text.RegularExpressions;

namespace PlaywrightTests.Utilities;

public static class TextProcessing
{
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var text = input;
        text = Regex.Replace(text, "\\[[^\\]]*\\]", " "); // drop footnotes like [1]
        text = Regex.Replace(text, "[^\\w\\s']", " ");    // strip punctuation, keep words/apostrophes
        text = Regex.Replace(text, "\\s+", " ").Trim();
        return text.ToLowerInvariant();
    }

    public static int CountUniqueWords(string normalizedText)
    {
        if (string.IsNullOrWhiteSpace(normalizedText))
        {
            return 0;
        }

        var words = normalizedText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Distinct(StringComparer.OrdinalIgnoreCase).Count();
    }
}
