using System.Collections.Concurrent;
using System.Globalization;
using BlazorBlueprint.Primitives;

namespace Bearcat.Website.Pages.ManageReleases;

public static class PrimaryLanguageSelectOptions
{
    private static readonly ConcurrentDictionary<
        string,
        IReadOnlyList<SelectOption<string>>
    > LanguageOptionsByUiCultureName = new();

    public static IReadOnlyList<SelectOption<string>> Create(string notSetText)
    {
        var languageOptions = LanguageOptionsByUiCultureName.GetOrAdd(
            CultureInfo.CurrentUICulture.Name,
            _ => BuildLanguageOptionsInCurrentUiCulture()
        );

        return new[] { new SelectOption<string>(string.Empty, notSetText) }
            .Concat(languageOptions)
            .ToList();
    }

    private static IReadOnlyList<SelectOption<string>> BuildLanguageOptionsInCurrentUiCulture()
    {
        var displayNameComparer = StringComparer.Create(
            CultureInfo.CurrentUICulture,
            ignoreCase: true
        );

        return CultureInfo
            .GetCultures(CultureTypes.NeutralCultures)
            .Where(culture => culture.TwoLetterISOLanguageName.Length == 2)
            .DistinctBy(culture => culture.TwoLetterISOLanguageName)
            .Select(culture => new SelectOption<string>(
                culture.TwoLetterISOLanguageName,
                culture.DisplayName
            ))
            .OrderBy(option => option.Text, displayNameComparer)
            .ToList();
    }
}
