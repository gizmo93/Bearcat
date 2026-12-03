using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Repositories;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition;

public class ReleaseLinkCrypterAdditionService(
    IReleaseLinkCrypterAdditionRepository repository,
    IReleaseReadRepository releaseReadRepository,
    ReleasePostQueueRequeueService postQueueRequeueService,
    ILogger<ReleaseLinkCrypterAdditionService> logger
)
{
    public async Task<ReleaseLinkCrypterAdditionPreview> GetPreviewAsync(
        ReleaseSearchQuery query,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await GetPreviewAsync(releaseIds, request, cancellationToken);
    }

    public async Task<ReleaseLinkCrypterAdditionPreview> GetPreviewAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var uploadConfigCandidates = await repository.GetUploadConfigCandidatesAsync(
            releaseIds,
            request,
            cancellationToken
        );

        return ReleaseLinkCrypterAdditionPreview.Create(uploadConfigCandidates);
    }

    public async Task<ReleaseLinkCrypterAdditionResult> ExecuteAsync(
        ReleaseSearchQuery query,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
            query,
            cancellationToken
        );

        return await ExecuteAsync(releaseIds, request, cancellationToken);
    }

    public async Task<ReleaseLinkCrypterAdditionResult> ExecuteAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    )
    {
        var uploadConfigCandidates = await repository.GetUploadConfigCandidatesAsync(
            releaseIds,
            request,
            cancellationToken
        );

        var eligibleUploadConfigCandidates = uploadConfigCandidates
            .Where(candidate => candidate.GetSkipReason() is null)
            .ToList();

        var uploadConfigLinkCrypters = eligibleUploadConfigCandidates
            .Select(candidate => request.CreateUploadConfigLinkCrypter(candidate.Id))
            .ToList();

        var affectedReleaseIds = eligibleUploadConfigCandidates
            .Select(candidate => candidate.ReleaseId)
            .Distinct()
            .ToList();

        await repository.AddLinkCryptersAsync(uploadConfigLinkCrypters, cancellationToken);

        logger.LogInformation(
            "Added link crypter registration {LinkCrypterRegistrationId} to {UploadConfigCount} upload configs of {ReleaseCount} releases",
            request.LinkCrypterRegistrationId,
            uploadConfigLinkCrypters.Count,
            affectedReleaseIds.Count
        );

        var requeuedReleaseCount = request.RequeueAffectedReleases
            ? await postQueueRequeueService.ExecuteAsync(affectedReleaseIds, cancellationToken)
            : 0;

        return new ReleaseLinkCrypterAdditionResult(
            AddedUploadConfigLinkCrypterCount: uploadConfigLinkCrypters.Count,
            RequeuedReleaseCount: requeuedReleaseCount
        );
    }
}
