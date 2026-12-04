using Bearcat.Domain.UseCases.ManageReleases.ReadModels;

namespace Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;

public static class ReleaseTitleSelector
{
    public static string SelectTitle(
        string releaseName,
        ReleaseInfoReadModel? info,
        ReleaseMetadataReadModel? metadata,
        bool isMetadataFromMediaDatabase,
        string? classificationTitle
    )
    {
        var releaseNames = new List<string> { NormalizeForComparison(releaseName) };

        if (info is not null)
        {
            releaseNames.Add(NormalizeForComparison(info.ReleaseName));
        }

        var candidates = new List<string?>
        {
            isMetadataFromMediaDatabase ? metadata?.Title : null,
            info
                ?.ExternalInfos.Select(externalInfo => externalInfo.Title)
                .FirstOrDefault(title => !string.IsNullOrWhiteSpace(title)),
            classificationTitle,
        };

        return candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate))
            .Select(candidate => candidate!.Trim())
            .FirstOrDefault(candidate =>
                !releaseNames.Contains(
                    NormalizeForComparison(candidate),
                    StringComparer.OrdinalIgnoreCase
                )
            )
            ?? string.Empty;
    }

    private static string NormalizeForComparison(string value)
    {
        return value.Replace('.', ' ').Replace('_', ' ').Trim();
    }
}
