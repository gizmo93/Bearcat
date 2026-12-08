using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Microsoft.Extensions.Logging;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;

public class ReleasePostQueueRequeueService(
    IReleasePostQueueRequeueRepository repository,
    IReleaseReadRepository releaseReadRepository,
    TimeProvider timeProvider,
    ILogger<ReleasePostQueueRequeueService> logger
)
{
    public async Task<ReleasePostQueueRequeuePreview> GetPreviewAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await GetPreviewAsync(releaseIds, cancellationToken);
    }

    public async Task<ReleasePostQueueRequeuePreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(releaseIds, cancellationToken);

        return ReleasePostQueueRequeuePreview.Create(candidates);
    }

    public async Task<int> ExecuteAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await ExecuteAsync(releaseIds, cancellationToken);
    }

    public async Task<int> ExecuteAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(releaseIds, cancellationToken);

        var releaseIdsToRequeue = candidates
            .Where(candidate => candidate.GetSkipReason() is null)
            .Select(candidate => candidate.ReleaseId)
            .ToList();

        await repository.MarkRequeuedAsync(
            releaseIds: releaseIdsToRequeue,
            requeuedAt: timeProvider.GetLocalNow(),
            cancellationToken: cancellationToken
        );

        logger.LogInformation(
            "Put {RequeuedReleaseCount} of {SelectedReleaseCount} selected releases back into the post queue",
            releaseIdsToRequeue.Count,
            releaseIds.Count
        );

        return releaseIdsToRequeue.Count;
    }
}
