namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;

public sealed record ReleaseCollectionPostQueueRequeueCandidate(
    int ReleaseCollectionId,
    bool IsPosted,
    bool HasCompletedUpload
)
{
    public ReleaseCollectionPostQueueRequeueSkipReason? GetSkipReason()
    {
        if (!IsPosted)
        {
            return ReleaseCollectionPostQueueRequeueSkipReason.NeverPosted;
        }

        if (!HasCompletedUpload)
        {
            return ReleaseCollectionPostQueueRequeueSkipReason.NoCompletedUpload;
        }

        return null;
    }
}
