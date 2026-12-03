using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;
using Bearcat.Domain.UseCases.ManageImageUploadConfigs;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition;

public class ReleaseCollectionImageHosterAdditionService(
    IReleaseCollectionImageHosterAdditionRepository repository,
    IReleaseCollectionReadRepository releaseCollectionReadRepository,
    ImageUploadConfigService imageUploadConfigService,
    ReleaseCollectionPostQueueRequeueService postQueueRequeueService,
    ILogger<ReleaseCollectionImageHosterAdditionService> logger
)
{
    public async Task<ReleaseCollectionImageHosterAdditionPreview> GetPreviewAsync(
        ReleaseCollectionSearchQuery query,
        ReleaseCollectionImageHosterAdditionRequest request,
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

    public async Task<ReleaseCollectionImageHosterAdditionPreview> GetPreviewAsync(
        IReadOnlyList<int> releaseCollectionIds,
        ReleaseCollectionImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseCollectionIds,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        return ReleaseCollectionImageHosterAdditionPreview.Create(candidates);
    }

    public async Task<ReleaseCollectionImageHosterAdditionResult> ExecuteAsync(
        ReleaseCollectionSearchQuery query,
        ReleaseCollectionImageHosterAdditionRequest request,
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

    public async Task<ReleaseCollectionImageHosterAdditionResult> ExecuteAsync(
        IReadOnlyList<int> releaseCollectionIds,
        ReleaseCollectionImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseCollectionIds,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        var affectedReleaseCollectionIds = candidates
            .Where(candidate => !candidate.IsAlreadyPresent)
            .Select(candidate => candidate.ReleaseCollectionId)
            .ToList();

        var name = await imageUploadConfigService.ResolveNameAsync(
            request.Name,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        var imageUploadConfigs = affectedReleaseCollectionIds
            .Select(releaseCollectionId =>
                request.CreateImageUploadConfig(releaseCollectionId, name)
            )
            .ToList();

        await repository.AddImageUploadConfigsAsync(imageUploadConfigs, cancellationToken);

        logger.LogInformation(
            "Added image hoster registration {ImageHosterRegistrationId} to {ReleaseCollectionCount} release collections",
            request.ImageHosterRegistrationId,
            imageUploadConfigs.Count
        );

        var requeuedReleaseCollectionCount = request.RequeueAffectedReleaseCollections
            ? await postQueueRequeueService.ExecuteAsync(
                affectedReleaseCollectionIds,
                cancellationToken
            )
            : 0;

        return new ReleaseCollectionImageHosterAdditionResult(
            AddedImageUploadConfigCount: imageUploadConfigs.Count,
            RequeuedReleaseCollectionCount: requeuedReleaseCollectionCount
        );
    }
}
