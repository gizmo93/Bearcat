namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;

public enum ReleaseCollectionPostQueueRequeueSkipReason
{
    NeverPosted = 1,
    NoCompletedUpload = 2,
}
