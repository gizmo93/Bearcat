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

    public async Task<IReadOnlyList<ReleasePostQueueRequeueCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<ReleasePostQueueRequeueCandidate>();

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            candidates.AddRange(
                await dbRead
                    .Releases.Where(r => releaseIdChunk.Contains(r.Id))
                    .Select(r => new ReleasePostQueueRequeueCandidate(
                        ReleaseId: r.Id,
                        IsPosted: r.UploadsPostedAt != null,
                        HasCompletedUpload: r.UploadConfigs.AsQueryable()
                            .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
                            .Any(uc =>
                                uc.CollectionUploadSlotId == null
                                && uc.Uploads.Any(u =>
                                    u.UploadState == UploadState.Completed && u.UploadedAt != null
                                )
                            )
                    ))
                    .ToListAsync(cancellationToken)
            );
        }

        return candidates;
    }

    public async Task MarkRequeuedAsync(
        IReadOnlyList<int> releaseIds,
        DateTime requeuedAt,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbWrite.Database.BeginTransactionAsync(
            cancellationToken
        );

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            await dbWrite
                .Releases.Where(r => releaseIdChunk.Contains(r.Id))
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(r => r.UploadsPostedAt, (DateTime?)null)
                            .SetProperty(r => r.PostQueueRequeuedAt, requeuedAt),
                    cancellationToken
                );
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
