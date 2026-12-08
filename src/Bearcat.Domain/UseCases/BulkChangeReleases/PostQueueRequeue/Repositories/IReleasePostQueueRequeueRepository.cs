using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;

public interface IReleasePostQueueRequeueRepository
{
    Task<IReadOnlyList<ReleasePostQueueRequeueCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    );

    Task MarkRequeuedAsync(
        IReadOnlyList<int> releaseIds,
        DateTime requeuedAt,
        CancellationToken cancellationToken
    );
}
