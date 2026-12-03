namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

public sealed record ReleasePostQueueRequeuePreview(
    int MatchingReleaseCount,
    int ReleaseCountToRequeue,
    int SkippedNeverPostedReleaseCount,
    int SkippedWithoutCompletedUploadReleaseCount
);
