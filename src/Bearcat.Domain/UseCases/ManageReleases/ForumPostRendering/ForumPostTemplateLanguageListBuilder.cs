using System.Globalization;
using Bearcat.Domain.Shared;

namespace Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;

public static class ForumPostTemplateLanguageListBuilder
{
    private const string UndeterminedLanguageCode = "und";

    private const string FallbackDisplayLanguageCode = "en";

    public static List<string> BuildLanguageCodes(
        IReadOnlyList<string?> streamLanguages,
        string? primaryLanguageCode
    )
    {
        var primaryCode = NormalizeLanguageCode(primaryLanguageCode);

        return streamLanguages
            .Select(NormalizeLanguageCode)
            .Where(code => code.Length > 0 && code != UndeterminedLanguageCode)
            .Distinct()
            .OrderByDescending(code => code == primaryCode)
            .ToList();
    }

    public static List<string> BuildLanguageNames(
        IReadOnlyList<string> languageCodes,
        string? primaryLanguageCode
    )
    {
        var displayCulture = FindCulture(primaryLanguageCode)
            ?? CultureInfo.GetCultureInfo(FallbackDisplayLanguageCode);

        var previousUiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = displayCulture;

        try
        {
            return languageCodes.Select(GetLanguageDisplayName).ToList();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    private static string NormalizeLanguageCode(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return string.Empty;
        }

        var languageName = LanguageCatalog.Resolve(language);

        var twoLetterCode = languageName is null
            ? null
            : LanguageCatalog.GetTwoLetterCodeOrDefault(languageName);

        return twoLetterCode ?? language.Trim().ToLowerInvariant();
    }

    private static string GetLanguageDisplayName(string languageCode)
    {
        return FindCulture(languageCode)?.DisplayName ?? languageCode;
    }

    private static CultureInfo? FindCulture(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return null;
        }

        try
        {
            return CultureInfo.GetCultureInfo(languageCode);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
