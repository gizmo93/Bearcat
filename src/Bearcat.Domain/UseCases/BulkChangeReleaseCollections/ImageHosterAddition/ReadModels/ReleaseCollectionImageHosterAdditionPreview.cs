namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;

public sealed record ReleaseCollectionImageHosterAdditionPreview(
    int ReleaseCollectionCountToExtend,
    int SkippedAlreadyPresentReleaseCollectionCount
)
{
    public static ReleaseCollectionImageHosterAdditionPreview Create(
        IReadOnlyList<CollectionImageHosterAdditionCandidate> candidates
    )
    {
        return new ReleaseCollectionImageHosterAdditionPreview(
            ReleaseCollectionCountToExtend: candidates.Count(candidate =>
                !candidate.IsAlreadyPresent
            ),
            SkippedAlreadyPresentReleaseCollectionCount: candidates.Count(candidate =>
                candidate.IsAlreadyPresent
            )
        );
    }
}
