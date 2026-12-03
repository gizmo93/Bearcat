using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;
using Bearcat.Domain.UseCases.ManageImageUploadConfigs;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition;

public class ReleaseImageHosterAdditionService(
    IReleaseImageHosterAdditionRepository repository,
    IReleaseReadRepository releaseReadRepository,
    ImageUploadConfigService imageUploadConfigService,
    ReleasePostQueueRequeueService postQueueRequeueService,
    ILogger<ReleaseImageHosterAdditionService> logger
)
{
    public async Task<ReleaseImageHosterAdditionPreview> GetPreviewAsync(
        ReleaseSearchQuery query,
        ReleaseImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await GetPreviewAsync(releaseIds, request, cancellationToken);
    }

    public async Task<ReleaseImageHosterAdditionPreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseIds,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        return ReleaseImageHosterAdditionPreview.Create(candidates);
    }

    public async Task<ReleaseImageHosterAdditionResult> ExecuteAsync(
        ReleaseSearchQuery query,
        ReleaseImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await ExecuteAsync(releaseIds, request, cancellationToken);
    }

    public async Task<ReleaseImageHosterAdditionResult> ExecuteAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseImageHosterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var candidates = await repository.GetCandidatesAsync(
            releaseIds,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        var affectedReleaseIds = candidates
            .Where(candidate => !candidate.IsAlreadyPresent)
            .Select(candidate => candidate.ReleaseId)
            .ToList();

        var name = await imageUploadConfigService.ResolveNameAsync(
            request.Name,
            request.ImageHosterRegistrationId,
            cancellationToken
        );

        var imageUploadConfigs = affectedReleaseIds
            .Select(releaseId => request.CreateImageUploadConfig(releaseId, name))
            .ToList();

        await repository.AddImageUploadConfigsAsync(imageUploadConfigs, cancellationToken);

        logger.LogInformation(
            "Added image hoster registration {ImageHosterRegistrationId} to {ReleaseCount} releases",
            request.ImageHosterRegistrationId,
            imageUploadConfigs.Count
        );

        var requeuedReleaseCount = request.RequeueAffectedReleases
            ? await postQueueRequeueService.ExecuteAsync(affectedReleaseIds, cancellationToken)
            : 0;

        return new ReleaseImageHosterAdditionResult(
            AddedImageUploadConfigCount: imageUploadConfigs.Count,
            RequeuedReleaseCount: requeuedReleaseCount
        );
    }
}
