using System.Linq.Expressions;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleasePostQueueRequeueRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleasePostQueueRequeueRepository
{
    private const int MaximumIdsPerQuery = 1000;

    private static readonly Expression<Func<Release, bool>> CanBeRequeued = r =>
        r.UploadsPostedAt != null
        && r.UploadConfigs.AsQueryable()
            .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
            .Any(uc =>
                uc.CollectionUploadSlotId == null
                && uc.Uploads.Any(u =>
                    u.UploadState == UploadState.Completed && u.UploadedAt != null
                )
            );

    public async Task<ReleasePostQueueRequeuePreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        var matchingReleaseCount = 0;
        var neverPostedReleaseCount = 0;
        var releaseCountToRequeue = 0;

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            var releasesInChunk = dbRead.Releases.Where(r => releaseIdChunk.Contains(r.Id));

            var neverPostedFlags = await releasesInChunk
                .Select(r => r.UploadsPostedAt == null)
                .ToListAsync(cancellationToken);

            matchingReleaseCount += neverPostedFlags.Count;
            neverPostedReleaseCount += neverPostedFlags.Count(isNeverPosted => isNeverPosted);

            releaseCountToRequeue += await releasesInChunk.CountAsync(
                CanBeRequeued,
                cancellationToken
            );
        }

        return new ReleasePostQueueRequeuePreview(
            MatchingReleaseCount: matchingReleaseCount,
            ReleaseCountToRequeue: releaseCountToRequeue,
            SkippedNeverPostedReleaseCount: neverPostedReleaseCount,
            SkippedWithoutCompletedUploadReleaseCount: matchingReleaseCount
                - neverPostedReleaseCount
                - releaseCountToRequeue
        );
    }

    public async Task<int> RequeueReleasesAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbWrite.Database.BeginTransactionAsync(
            cancellationToken
        );

        var requeuedReleaseCount = 0;

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            requeuedReleaseCount += await dbWrite
                .Releases.Where(r => releaseIdChunk.Contains(r.Id))
                .Where(CanBeRequeued)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(r => r.UploadsPostedAt, (DateTime?)null),
                    cancellationToken
                );
        }

        await transaction.CommitAsync(cancellationToken);

        return requeuedReleaseCount;
    }
}
