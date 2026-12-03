using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition;

public class ReleaseCollectionLinkCrypterAdditionService(
    IReleaseCollectionLinkCrypterAdditionRepository repository,
    IReleaseCollectionReadRepository releaseCollectionReadRepository,
    ReleaseCollectionPostQueueRequeueService postQueueRequeueService,
    ILogger<ReleaseCollectionLinkCrypterAdditionService> logger
)
{
    public async Task<ReleaseCollectionLinkCrypterAdditionPreview> GetPreviewAsync(
        ReleaseCollectionSearchQuery query,
        ReleaseCollectionLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseCollectionIds =
            await releaseCollectionReadRepository.GetReleaseCollectionIdsOfSearchAsync(
                query,
                cancellationToken
            );

        return await GetPreviewAsync(releaseCollectionIds, request, cancellationToken);
    }

    public async Task<ReleaseCollectionLinkCrypterAdditionPreview> GetPreviewAsync(
        IReadOnlyList<int> releaseCollectionIds,
        ReleaseCollectionLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var uploadConfigCandidates = await repository.GetUploadConfigCandidatesAsync(
            releaseCollectionIds: releaseCollectionIds,
            linkCrypterRegistrationId: request.LinkCrypterRegistrationId,
            hosterClassName: request.HosterClassName,
            cancellationToken: cancellationToken
        );

        return ReleaseCollectionLinkCrypterAdditionPreview.Create(uploadConfigCandidates);
    }

    public async Task<ReleaseCollectionLinkCrypterAdditionResult> ExecuteAsync(
        ReleaseCollectionSearchQuery query,
        ReleaseCollectionLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseCollectionIds =
            await releaseCollectionReadRepository.GetReleaseCollectionIdsOfSearchAsync(
                query,
                cancellationToken
            );

        return await ExecuteAsync(releaseCollectionIds, request, cancellationToken);
    }

    public async Task<ReleaseCollectionLinkCrypterAdditionResult> ExecuteAsync(
        IReadOnlyList<int> releaseCollectionIds,
        ReleaseCollectionLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var uploadConfigCandidates = await repository.GetUploadConfigCandidatesAsync(
            releaseCollectionIds: releaseCollectionIds,
            linkCrypterRegistrationId: request.LinkCrypterRegistrationId,
            hosterClassName: request.HosterClassName,
            cancellationToken: cancellationToken
        );

        var eligibleUploadConfigCandidates = uploadConfigCandidates
            .Where(candidate => candidate.GetSkipReason() is null)
            .ToList();

        var uploadConfigLinkCrypters = eligibleUploadConfigCandidates
            .Select(candidate => request.CreateUploadConfigLinkCrypter(candidate.UploadConfigId))
            .ToList();

        var extendedUploadSlotCount = eligibleUploadConfigCandidates
            .Select(candidate => candidate.CollectionUploadSlotId)
            .Distinct()
            .Count();

        var affectedReleaseCollectionIds = eligibleUploadConfigCandidates
            .Select(candidate => candidate.ReleaseCollectionId)
            .Distinct()
            .ToList();

        await repository.AddLinkCryptersAsync(uploadConfigLinkCrypters, cancellationToken);

        logger.LogInformation(
            "Added link crypter registration {LinkCrypterRegistrationId} to {UploadSlotCount} upload slots of {ReleaseCollectionCount} release collections",
            request.LinkCrypterRegistrationId,
            extendedUploadSlotCount,
            affectedReleaseCollectionIds.Count
        );

        var requeuedReleaseCollectionCount = request.RequeueAffectedReleaseCollections
            ? await postQueueRequeueService.ExecuteAsync(
                affectedReleaseCollectionIds,
                cancellationToken
            )
            : 0;

        return new ReleaseCollectionLinkCrypterAdditionResult(
            ExtendedUploadSlotCount: extendedUploadSlotCount,
            RequeuedReleaseCollectionCount: requeuedReleaseCollectionCount
        );
    }
}
