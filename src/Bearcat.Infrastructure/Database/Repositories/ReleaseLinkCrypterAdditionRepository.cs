using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseLinkCrypterAdditionRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite
) : IReleaseLinkCrypterAdditionRepository
{
    private const int MaximumIdsPerQuery = 1000;
    private const int MaximumRowsPerSave = 1000;

    public async Task<IReadOnlyList<LinkCrypterAdditionCandidate>> GetUploadConfigCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var candidates = new List<LinkCrypterAdditionCandidate>();

        foreach (var releaseIdChunk in releaseIds.Chunk(MaximumIdsPerQuery))
        {
            candidates.AddRange(
                await GetUploadConfigCandidatesOfChunkAsync(
                    releaseIdChunk,
                    request,
                    cancellationToken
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

    private async Task<List<LinkCrypterAdditionCandidate>> GetUploadConfigCandidatesOfChunkAsync(
        int[] releaseIds,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var linkCrypterRegistrationId = request.LinkCrypterRegistrationId;
        var password = request.GetUploadConfigPassword();
        var enableCaptcha = request.EnableCaptcha;
        var enableContainerDownload = request.EnableContainerDownload;
        var enableClickAndLoad = request.EnableClickAndLoad;

        var requiresSameAllHostersSettings =
            request.ContainerScope == LinkCrypterContainerScope.ReleaseAllHosters;

        var uploadConfigsOfReleases = dbRead.UploadConfigs.Where(uploadConfig =>
            releaseIds.Contains(uploadConfig.ReleaseId)
        );

        if (request.HosterClassName is { } hosterClassName)
        {
            uploadConfigsOfReleases = uploadConfigsOfReleases.Where(uploadConfig =>
                uploadConfig.HosterAccountPoolId == null
                    ? uploadConfig.HosterRegistration!.HosterClassName == hosterClassName
                    : uploadConfig.HosterAccountPool!.HosterClassName == hosterClassName
            );
        }

        var rows = await uploadConfigsOfReleases
            .Select(uploadConfig => new
            {
                uploadConfig.Id,
                uploadConfig.ReleaseId,
                IsVideoUploadSource = uploadConfig.UploadSource == UploadSource.VideoFiles,
                IsCollectionSlot = uploadConfig.CollectionUploadSlotId != null,
                IsAlreadyPresent = uploadConfig.LinkCrypters.Any(linkCrypter =>
                    linkCrypter.LinkCrypterRegistrationId == linkCrypterRegistrationId
                    && linkCrypter.ContainerScope != LinkCrypterContainerScope.ReleaseCollection
                ),
                HasDifferentAllHostersSettings = requiresSameAllHostersSettings
                    && uploadConfig.Release.UploadConfigs.Any(otherUploadConfig =>
                        otherUploadConfig.LinkCrypters.Any(linkCrypter =>
                            linkCrypter.LinkCrypterRegistrationId == linkCrypterRegistrationId
                            && linkCrypter.ContainerScope
                                == LinkCrypterContainerScope.ReleaseAllHosters
                            && (
                                linkCrypter.Password != password
                                || linkCrypter.EnableCaptcha != enableCaptcha
                                || linkCrypter.EnableContainerDownload != enableContainerDownload
                                || linkCrypter.EnableClickAndLoad != enableClickAndLoad
                            )
                        )
                    ),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new LinkCrypterAdditionCandidate(
                Id: row.Id,
                ReleaseId: row.ReleaseId,
                IsVideoUploadSource: row.IsVideoUploadSource,
                IsCollectionSlot: row.IsCollectionSlot,
                IsAlreadyPresent: row.IsAlreadyPresent,
                HasDifferentAllHostersSettings: row.HasDifferentAllHostersSettings
            ))
            .ToList();
    }
}
