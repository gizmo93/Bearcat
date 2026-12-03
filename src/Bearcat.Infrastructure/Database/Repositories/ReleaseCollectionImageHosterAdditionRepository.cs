using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseCollectionImageHosterAdditionRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleaseCollectionImageHosterAdditionRepository
{
    private const int MaximumIdsPerQuery = 1000;
    private const int MaximumRowsPerSave = 1000;

    public async Task<IReadOnlyList<CollectionImageHosterAdditionCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        int imageHosterRegistrationId,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<CollectionImageHosterAdditionCandidate>();

        foreach (var releaseCollectionIdChunk in releaseCollectionIds.Chunk(MaximumIdsPerQuery))
        {
            var rows = await dbRead
                .ReleaseCollections.Where(releaseCollection =>
                    releaseCollectionIdChunk.Contains(releaseCollection.Id)
                )
                .Select(releaseCollection => new
                {
                    releaseCollection.Id,
                    IsAlreadyPresent = releaseCollection.ImageUploadConfigs.Any(imageUploadConfig =>
                        imageUploadConfig.ImageHosterRegistrationId == imageHosterRegistrationId
                    ),
                })
                .ToListAsync(cancellationToken);

            candidates.AddRange(
                rows.Select(row => new CollectionImageHosterAdditionCandidate(
                    ReleaseCollectionId: row.Id,
                    IsAlreadyPresent: row.IsAlreadyPresent
                ))
            );
        }

        return candidates;
    }

    public async Task AddImageUploadConfigsAsync(
        IReadOnlyList<ImageUploadConfig> imageUploadConfigs,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbWrite.Database.BeginTransactionAsync(
            cancellationToken
        );

        foreach (var imageUploadConfigChunk in imageUploadConfigs.Chunk(MaximumRowsPerSave))
        {
            dbWrite.ImageUploadConfigs.AddRange(imageUploadConfigChunk);
            await dbWrite.SaveChangesAsync(cancellationToken);
            dbWrite.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
