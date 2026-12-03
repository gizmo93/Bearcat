using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseImageHosterAdditionRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleaseImageHosterAdditionRepository
{
    private const int MaximumIdsPerQuery = 1000;
    private const int MaximumRowsPerSave = 1000;

    public async Task<IReadOnlyList<ImageHosterAdditionCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        int imageHosterRegistrationId,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<ImageHosterAdditionCandidate>();

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            var rows = await dbRead
                .Releases.Where(release => releaseIdChunk.Contains(release.Id))
                .Select(release => new
                {
                    release.Id,
                    IsAlreadyPresent = release.ImageUploadConfigs.Any(imageUploadConfig =>
                        imageUploadConfig.ImageHosterRegistrationId == imageHosterRegistrationId
                    ),
                })
                .ToListAsync(cancellationToken);

            candidates.AddRange(
                rows.Select(row => new ImageHosterAdditionCandidate(
                    ReleaseId: row.Id,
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
