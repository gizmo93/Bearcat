using System.Text.RegularExpressions;
using Bearcat.Domain.Shared;

namespace Bearcat.Domain.UseCases.ManageReleases.Parsers;

public static partial class ExternalSubtitleLanguageParser
{
    private const string UnknownVobSubLanguage = "--";

    private static readonly HashSet<string> FileNameFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "forced",
        "sdh",
        "cc",
        "hi",
    };

    public static List<string?> ParseVobSubIndexLanguages(IReadOnlyList<string> lines)
    {
        var languages = lines
            .Select(line => VobSubIndexLanguageRegex().Match(line))
            .Where(match => match.Success)
            .Select(match => ToVobSubLanguage(match.Groups[1].Value))
            .ToList();

        return languages.Count == 0 ? [null] : languages;
    }

    public static string? ParseFileNameLanguage(string filePath)
    {
        var tokens = Path.GetFileNameWithoutExtension(filePath).Split('.');
        var languageTokenIndex = tokens.Length - 1;

        if (FileNameFlags.Contains(tokens[languageTokenIndex]))
        {
            languageTokenIndex--;
        }

        if (languageTokenIndex < 0)
        {
            return null;
        }

        var languageName = LanguageCatalog.Resolve(tokens[languageTokenIndex]);

        return languageName is null
            ? null
            : LanguageCatalog.GetTwoLetterCodeOrDefault(languageName);
    }

    private static string? ToVobSubLanguage(string value)
    {
        var language = value.Trim();

        return language.Length == 0 || language == UnknownVobSubLanguage ? null : language;
    }

    [GeneratedRegex(@"^\s*id:\s*([^,]*),\s*index:\s*\d+")]
    private static partial Regex VobSubIndexLanguageRegex();
}
