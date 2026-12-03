namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;

public sealed record ReleaseLinkCrypterAdditionPreview(
    int AffectedReleaseCount,
    int UploadConfigCountToExtend,
    int SkippedVideoUploadConfigCount,
    int SkippedCollectionSlotUploadConfigCount,
    int SkippedAlreadyPresentUploadConfigCount,
    int SkippedDifferentSettingsUploadConfigCount
)
{
    public static ReleaseLinkCrypterAdditionPreview Create(
        IReadOnlyList<LinkCrypterAdditionCandidate> uploadConfigCandidates
    )
    {
        var skipReasons = uploadConfigCandidates
            .Select(candidate => candidate.GetSkipReason())
            .ToList();

        return new ReleaseLinkCrypterAdditionPreview(
            AffectedReleaseCount: uploadConfigCandidates
                .Where(candidate => candidate.GetSkipReason() is null)
                .Select(candidate => candidate.ReleaseId)
                .Distinct()
                .Count(),
            UploadConfigCountToExtend: skipReasons.Count(reason => reason is null),
            SkippedVideoUploadConfigCount: skipReasons.Count(reason =>
                reason == LinkCrypterAdditionSkipReason.VideoUploadSource
            ),
            SkippedCollectionSlotUploadConfigCount: skipReasons.Count(reason =>
                reason == LinkCrypterAdditionSkipReason.CollectionSlot
            ),
            SkippedAlreadyPresentUploadConfigCount: skipReasons.Count(reason =>
                reason == LinkCrypterAdditionSkipReason.AlreadyPresent
            ),
            SkippedDifferentSettingsUploadConfigCount: skipReasons.Count(reason =>
                reason == LinkCrypterAdditionSkipReason.DifferentAllHostersSettings
            )
        );
    }
}
