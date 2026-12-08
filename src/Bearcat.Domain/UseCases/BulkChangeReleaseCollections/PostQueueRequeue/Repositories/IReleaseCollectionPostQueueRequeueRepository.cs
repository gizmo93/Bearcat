using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.Repositories;

public interface IReleaseCollectionPostQueueRequeueRepository
{
    Task<IReadOnlyList<ReleaseCollectionPostQueueRequeueCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken
    );

    Task MarkRequeuedAsync(
        IReadOnlyList<int> releaseCollectionIds,
        DateTime requeuedAt,
        CancellationToken cancellationToken
    );
}
