namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

public sealed record ReleasePostQueueRequeuePreview(
    int ReleaseCountToRequeue,
    int SkippedNeverPostedReleaseCount,
    int SkippedWithoutCompletedUploadReleaseCount
)
{
    public static ReleasePostQueueRequeuePreview Create(
        IReadOnlyList<ReleasePostQueueRequeueCandidate> candidates
    )
    {
        return new ReleasePostQueueRequeuePreview(
            ReleaseCountToRequeue: candidates.Count(candidate => candidate.GetSkipReason() is null),
            SkippedNeverPostedReleaseCount: candidates.Count(candidate =>
                candidate.GetSkipReason() == ReleasePostQueueRequeueSkipReason.NeverPosted
            ),
            SkippedWithoutCompletedUploadReleaseCount: candidates.Count(candidate =>
                candidate.GetSkipReason() == ReleasePostQueueRequeueSkipReason.NoCompletedUpload
            )
        );
    }
}
