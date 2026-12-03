using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;

public class ReleasePostQueueRequeueService(
    IReleasePostQueueRequeueRepository repository,
    IReleaseReadRepository releaseReadRepository,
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

        return await repository.GetPreviewAsync(releaseIds, cancellationToken);
    }

    public async Task<ReleasePostQueueRequeuePreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        return await repository.GetPreviewAsync(releaseIds, cancellationToken);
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
        var requeuedReleaseCount = await repository.RequeueReleasesAsync(
            releaseIds,
            cancellationToken
        );

        logger.LogInformation(
            "Put {RequeuedReleaseCount} of {SelectedReleaseCount} selected releases back into the post queue",
            requeuedReleaseCount,
            releaseIds.Count
        );

        return requeuedReleaseCount;
    }
}
