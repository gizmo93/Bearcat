using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;

public interface IReleasePostQueueRequeueRepository
{
    Task<ReleasePostQueueRequeuePreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    );

    Task<int> RequeueReleasesAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    );
}
