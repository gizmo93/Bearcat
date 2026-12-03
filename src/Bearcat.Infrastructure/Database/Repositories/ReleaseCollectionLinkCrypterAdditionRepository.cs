using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseCollectionLinkCrypterAdditionRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleaseCollectionLinkCrypterAdditionRepository
{
    private const int MaximumIdsPerQuery = 1000;
    private const int MaximumRowsPerSave = 1000;

    public async Task<
        IReadOnlyList<CollectionLinkCrypterAdditionCandidate>
    > GetUploadConfigCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        int linkCrypterRegistrationId,
        string? hosterClassName,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<CollectionLinkCrypterAdditionCandidate>();

        foreach (var releaseCollectionIdChunk in releaseCollectionIds.Chunk(MaximumIdsPerQuery))
        {
            candidates.AddRange(
                await GetUploadConfigCandidatesOfChunkAsync(
                    releaseCollectionIds: releaseCollectionIdChunk,
                    linkCrypterRegistrationId: linkCrypterRegistrationId,
                    hosterClassName: hosterClassName,
                    cancellationToken: cancellationToken
                )
            );
        }

        return candidates;
    }

    public async Task AddLinkCryptersAsync(
        IReadOnlyList<UploadConfigLinkCrypter> uploadConfigLinkCrypters,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbWrite.Database.BeginTransactionAsync(
            cancellationToken
        );

        foreach (var linkCrypterChunk in uploadConfigLinkCrypters.Chunk(MaximumRowsPerSave))
        {
            dbWrite.UploadConfigLinkCrypters.AddRange(linkCrypterChunk);
            await dbWrite.SaveChangesAsync(cancellationToken);
            dbWrite.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<
        List<CollectionLinkCrypterAdditionCandidate>
    > GetUploadConfigCandidatesOfChunkAsync(
        int[] releaseCollectionIds,
        int linkCrypterRegistrationId,
        string? hosterClassName,
        CancellationToken cancellationToken
    )
    {
        var slotUploadConfigs = dbRead.UploadConfigs.Where(uploadConfig =>
            uploadConfig.CollectionUploadSlotId != null
            && releaseCollectionIds.Contains(uploadConfig.CollectionUploadSlot!.ReleaseCollectionId)
        );

        if (hosterClassName is not null)
        {
            slotUploadConfigs = slotUploadConfigs.Where(uploadConfig =>
                uploadConfig.CollectionUploadSlot!.UploadConfigs.Any(slotUploadConfig =>
                    slotUploadConfig.HosterAccountPoolId == null
                        ? slotUploadConfig.HosterRegistration!.HosterClassName == hosterClassName
                        : slotUploadConfig.HosterAccountPool!.HosterClassName == hosterClassName
                )
            );
        }

        var rows = await slotUploadConfigs
            .Select(uploadConfig => new
            {
                uploadConfig.Id,
                CollectionUploadSlotId = uploadConfig.CollectionUploadSlotId!.Value,
                uploadConfig.CollectionUploadSlot!.ReleaseCollectionId,
                IsVideoUploadSource = uploadConfig.UploadSource == UploadSource.VideoFiles,
                UploadSlotHasLinkCrypter = uploadConfig.CollectionUploadSlot.UploadConfigs.Any(
                    slotUploadConfig =>
                        slotUploadConfig.LinkCrypters.Any(linkCrypter =>
                            linkCrypter.LinkCrypterRegistrationId == linkCrypterRegistrationId
                            && linkCrypter.ContainerScope
                                == LinkCrypterContainerScope.ReleaseCollection
                        )
                ),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new CollectionLinkCrypterAdditionCandidate(
                UploadConfigId: row.Id,
                CollectionUploadSlotId: row.CollectionUploadSlotId,
                ReleaseCollectionId: row.ReleaseCollectionId,
                IsVideoUploadSource: row.IsVideoUploadSource,
                UploadSlotHasLinkCrypter: row.UploadSlotHasLinkCrypter
            ))
            .ToList();
    }
}
