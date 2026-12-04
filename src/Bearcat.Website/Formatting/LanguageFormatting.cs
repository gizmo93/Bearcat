using System.Globalization;

namespace Bearcat.Website.Formatting;

public static class LanguageFormatting
{
    public static string FormatLanguageWithCode(string languageCode)
    {
        var culture = CultureInfo.GetCultureInfo(languageCode);
        return $"{culture.DisplayName} ({culture.TwoLetterISOLanguageName})";
    }
}
