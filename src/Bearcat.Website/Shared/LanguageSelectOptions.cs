using System.Collections.Concurrent;
using System.Globalization;
using Bearcat.Domain.Shared;
using BlazorBlueprint.Primitives;

namespace Bearcat.Website.Shared;

public static class LanguageSelectOptions
{
    private static readonly ConcurrentDictionary<
        string,
        IReadOnlyList<SelectOption<string>>
    > IsoCodeOptionsByUiCultureName = new();

    private static readonly ConcurrentDictionary<
        string,
        IReadOnlyList<SelectOption<string>>
    > EnglishNameOptionsByUiCultureName = new();

    public static IReadOnlyList<SelectOption<string>> CreateWithIsoCodeValues(string notSetText)
    {
        return new[] { new SelectOption<string>(string.Empty, notSetText) }
            .Concat(GetIsoCodeOptionsInCurrentUiCulture())
            .ToList();
    }

    public static IReadOnlyList<SelectOption<string>> CreateWithEnglishNameValues()
    {
        return EnglishNameOptionsByUiCultureName.GetOrAdd(CultureInfo.CurrentUICulture.Name, _ =>
            BuildEnglishNameOptionsInCurrentUiCulture()
        );
    }

    private static IReadOnlyList<SelectOption<string>> GetIsoCodeOptionsInCurrentUiCulture()
    {
        return IsoCodeOptionsByUiCultureName.GetOrAdd(CultureInfo.CurrentUICulture.Name, _ =>
            BuildIsoCodeOptionsInCurrentUiCulture()
        );
    }

    private static IReadOnlyList<SelectOption<string>> BuildIsoCodeOptionsInCurrentUiCulture()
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

    private static IReadOnlyList<SelectOption<string>> BuildEnglishNameOptionsInCurrentUiCulture()
    {
        return GetIsoCodeOptionsInCurrentUiCulture()
            .Select(option => new
            {
                EnglishName = LanguageCatalog.Resolve(option.Value),
                option.Text,
            })
            .Where(language => language.EnglishName is not null)
            .DistinctBy(language => language.EnglishName)
            .Select(language => new SelectOption<string>(language.EnglishName!, language.Text))
            .ToList();
    }
}
