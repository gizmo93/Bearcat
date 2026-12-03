namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

public enum ReleasePostQueueRequeueSkipReason
{
    NeverPosted = 1,
    NoCompletedUpload = 2,
}
