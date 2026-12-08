using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;
using Microsoft.Extensions.Logging;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;

public class ReleaseCollectionPostQueueRequeueService(
    IReleaseCollectionPostQueueRequeueRepository repository,
    IReleaseCollectionReadRepository releaseCollectionReadRepository,
    TimeProvider timeProvider,
    ILogger<ReleaseCollectionPostQueueRequeueService> logger
)
{
    public async Task<ReleaseCollectionPostQueueRequeuePreview> GetPreviewAsync(
        ReleaseCollectionSearchQuery query,
        CancellationToken cancellationToken
    )
    {
        var releaseCollectionIds =
            await releaseCollectionReadRepository.GetReleaseCollectionIdsOfSearchAsync(
                query,
                cancellationToken
            );

        return await GetPreviewAsync(releaseCollectionIds, cancellationToken);
    }

    public async Task<ReleaseCollectionPostQueueRequeuePreview> GetPreviewAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseCollectionIds,
            cancellationToken
        );

        return ReleaseCollectionPostQueueRequeuePreview.Create(candidates);
    }

    public async Task<int> ExecuteAsync(
        ReleaseCollectionSearchQuery query,
        CancellationToken cancellationToken
    )
    {
        var releaseCollectionIds =
            await releaseCollectionReadRepository.GetReleaseCollectionIdsOfSearchAsync(
                query,
                cancellationToken
            );

        return await ExecuteAsync(releaseCollectionIds, cancellationToken);
    }

    public async Task<int> ExecuteAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseCollectionIds,
            cancellationToken
        );

        var releaseCollectionIdsToRequeue = candidates
            .Where(candidate => candidate.GetSkipReason() is null)
            .Select(candidate => candidate.ReleaseCollectionId)
            .ToList();

        await repository.MarkRequeuedAsync(
            releaseCollectionIds: releaseCollectionIdsToRequeue,
            requeuedAt: timeProvider.GetLocalNow(),
            cancellationToken: cancellationToken
        );

        logger.LogInformation(
            "Put {RequeuedReleaseCollectionCount} of {SelectedReleaseCollectionCount} selected release collections back into the post queue",
            releaseCollectionIdsToRequeue.Count,
            releaseCollectionIds.Count
        );

        return releaseCollectionIdsToRequeue.Count;
    }
}
