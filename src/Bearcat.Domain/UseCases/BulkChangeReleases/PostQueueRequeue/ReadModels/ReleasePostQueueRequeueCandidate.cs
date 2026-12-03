namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

public sealed record ReleasePostQueueRequeueCandidate(
    int ReleaseId,
    bool IsPosted,
    bool HasCompletedUpload
)
{
    public ReleasePostQueueRequeueSkipReason? GetSkipReason()
    {
        if (!IsPosted)
        {
            return ReleasePostQueueRequeueSkipReason.NeverPosted;
        }

        if (!HasCompletedUpload)
        {
            return ReleasePostQueueRequeueSkipReason.NoCompletedUpload;
        }

        return null;
    }
}
