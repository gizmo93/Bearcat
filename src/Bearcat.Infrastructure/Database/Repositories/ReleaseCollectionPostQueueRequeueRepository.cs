using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseCollectionPostQueueRequeueRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleaseCollectionPostQueueRequeueRepository
{
    private const int MaximumIdsPerQuery = 1000;

    public async Task<IReadOnlyList<ReleaseCollectionPostQueueRequeueCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<ReleaseCollectionPostQueueRequeueCandidate>();

        foreach (var releaseCollectionIdChunk in releaseCollectionIds.Chunk(MaximumIdsPerQuery))
        {
            candidates.AddRange(
                await dbRead
                    .ReleaseCollections.Where(c => releaseCollectionIdChunk.Contains(c.Id))
                    .Select(c => new ReleaseCollectionPostQueueRequeueCandidate(
                        ReleaseCollectionId: c.Id,
                        IsPosted: c.UploadsPostedAt != null,
                        HasCompletedUpload: c.Releases.Any(r =>
                            r.UploadConfigs.AsQueryable()
                                .Where(
                                    UploadTargetExpressions.UploadConfigHasActiveHosterRegistration
                                )
                                .Any(uc =>
                                    uc.CollectionUploadSlotId != null
                                    && uc.Uploads.Any(u =>
                                        u.UploadState == UploadState.Completed
                                        && u.UploadedAt != null
                                    )
                                )
                        )
                    ))
                    .ToListAsync(cancellationToken)
            );
        }

        return candidates;
    }

    public async Task MarkRequeuedAsync(
        IReadOnlyList<int> releaseCollectionIds,
        DateTime requeuedAt,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbWrite.Database.BeginTransactionAsync(
            cancellationToken
        );

        foreach (var releaseCollectionIdChunk in releaseCollectionIds.Chunk(MaximumIdsPerQuery))
        {
            await dbWrite
                .ReleaseCollections.Where(c => releaseCollectionIdChunk.Contains(c.Id))
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(c => c.UploadsPostedAt, (DateTime?)null)
                            .SetProperty(c => c.PostQueueRequeuedAt, requeuedAt),
                    cancellationToken
                );
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
