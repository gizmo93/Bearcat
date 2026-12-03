namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;

public sealed record ReleaseCollectionLinkCrypterAdditionPreview(
    int AffectedReleaseCollectionCount,
    int UploadSlotCountToExtend,
    int SkippedAlreadyPresentUploadSlotCount,
    int SkippedVideoUploadConfigCount
)
{
    public static ReleaseCollectionLinkCrypterAdditionPreview Create(
        IReadOnlyList<CollectionLinkCrypterAdditionCandidate> uploadConfigCandidates
    )
    {
        var eligibleUploadConfigCandidates = uploadConfigCandidates
            .Where(candidate => candidate.GetSkipReason() is null)
            .ToList();

        return new ReleaseCollectionLinkCrypterAdditionPreview(
            AffectedReleaseCollectionCount: eligibleUploadConfigCandidates
                .Select(candidate => candidate.ReleaseCollectionId)
                .Distinct()
                .Count(),
            UploadSlotCountToExtend: eligibleUploadConfigCandidates
                .Select(candidate => candidate.CollectionUploadSlotId)
                .Distinct()
                .Count(),
            SkippedAlreadyPresentUploadSlotCount: uploadConfigCandidates
                .Where(candidate => candidate.UploadSlotHasLinkCrypter)
                .Select(candidate => candidate.CollectionUploadSlotId)
                .Distinct()
                .Count(),
            SkippedVideoUploadConfigCount: uploadConfigCandidates.Count(candidate =>
                candidate.GetSkipReason()
                == CollectionLinkCrypterAdditionSkipReason.VideoUploadSource
            )
        );
    }
}
