namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;

public sealed record ReleaseCollectionPostQueueRequeuePreview(
    int ReleaseCollectionCountToRequeue,
    int SkippedNeverPostedReleaseCollectionCount,
    int SkippedWithoutCompletedUploadReleaseCollectionCount
)
{
    public static ReleaseCollectionPostQueueRequeuePreview Create(
        IReadOnlyList<ReleaseCollectionPostQueueRequeueCandidate> candidates
    )
    {
        return new ReleaseCollectionPostQueueRequeuePreview(
            ReleaseCollectionCountToRequeue: candidates.Count(candidate =>
                candidate.GetSkipReason() is null
            ),
            SkippedNeverPostedReleaseCollectionCount: candidates.Count(candidate =>
                candidate.GetSkipReason() == ReleaseCollectionPostQueueRequeueSkipReason.NeverPosted
            ),
            SkippedWithoutCompletedUploadReleaseCollectionCount: candidates.Count(candidate =>
                candidate.GetSkipReason()
                == ReleaseCollectionPostQueueRequeueSkipReason.NoCompletedUpload
            )
        );
    }
}
