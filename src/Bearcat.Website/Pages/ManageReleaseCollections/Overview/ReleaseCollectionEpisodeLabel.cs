using System.Globalization;
using System.Text.RegularExpressions;
using Bearcat.Domain.UseCases.ManageReleaseCollections.ReadModels;

namespace Bearcat.Website.Pages.ManageReleaseCollections.Overview;

public static partial class ReleaseCollectionEpisodeLabel
{
    public static IReadOnlyList<string?> GetEpisodeLabels(IReadOnlyList<string> releaseNames)
    {
        var seasonAndEpisodeMatches = releaseNames
            .Select(releaseName => SeasonAndEpisodeRegex().Match(releaseName))
            .ToList();

        var distinctSeasonCount = seasonAndEpisodeMatches
            .Where(match => match.Success)
            .Select(match => ParseGroup(match, "season"))
            .Distinct()
            .Count();

        var isSeasonShown = distinctSeasonCount > 1;

        return seasonAndEpisodeMatches
            .Select(match =>
                match.Success ? CreateEpisodeLabel(match, isSeasonShown) : (string?)null
            )
            .ToList();
    }

    public static IReadOnlyList<ReleaseCollectionReleaseReadModel> SortByEpisode(
        IReadOnlyList<ReleaseCollectionReleaseReadModel> releases
    )
    {
        var releasesWithMatch = releases
            .Select(release => new
            {
                Release = release,
                Match = SeasonAndEpisodeRegex().Match(release.Name),
            })
            .ToList();

        return releasesWithMatch
            .OrderBy(item => item.Match.Success ? 0 : 1)
            .ThenBy(item => item.Match.Success ? ParseGroup(item.Match, "season") : 0)
            .ThenBy(item => item.Match.Success ? ParseGroup(item.Match, "episode") : 0)
            .ThenBy(item => item.Release.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Release.ReleaseId)
            .Select(item => item.Release)
            .ToList();
    }

    private static int ParseGroup(Match match, string groupName) =>
        int.Parse(match.Groups[groupName].Value, CultureInfo.InvariantCulture);

    private static string CreateEpisodeLabel(Match match, bool isSeasonShown) =>
        isSeasonShown
            ? $"S{match.Groups["season"].Value}E{match.Groups["episode"].Value}"
            : $"E{match.Groups["episode"].Value}";

    [GeneratedRegex(@"S(?<season>\d{1,3})E(?<episode>\d{1,4})", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonAndEpisodeRegex();
}
