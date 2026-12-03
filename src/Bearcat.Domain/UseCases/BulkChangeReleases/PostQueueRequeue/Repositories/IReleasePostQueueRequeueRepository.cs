using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;

public interface IReleasePostQueueRequeueRepository
{
    Task<IReadOnlyList<ReleasePostQueueRequeueCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    );

    Task ClearUploadsPostedAtAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    );
}
