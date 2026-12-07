using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManagePostedLocations.Dto;
using Bearcat.Domain.UseCases.ManagePostedLocations.Repositories;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UseCases.ManagePostedLocations;

public class PostedLocationService(
    IPostedLocationWriteRepository writeRepository,
    IForumPostingActivityRepository activityRepository,
    TimeProvider timeProvider,
    ILogger<PostedLocationService> logger
)
{
    public Task<int> AddForReleaseAsync(
        int releaseId,
        string url,
        int? distributionSiteRegistrationId = null,
        int? forumPostTemplateId = null,
        CancellationToken cancellationToken = default
    )
    {
        return AddAsync(
            postedLocation: new PostedLocation
            {
                ReleaseId = releaseId,
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
                ForumPostTemplateId = forumPostTemplateId,
            },
            url: url,
            cancellationToken: cancellationToken
        );
    }

    public async Task<PostedLocationAddResult> AddForReleaseIfUrlIsNewAsync(
        int releaseId,
        string url,
        int? distributionSiteRegistrationId = null,
        int? forumPostTemplateId = null,
        CancellationToken cancellationToken = default
    )
    {
        var existingPostedLocationId = await writeRepository.FindReleasePostedLocationIdByUrlAsync(
            releaseId: releaseId,
            url: url.Trim(),
            cancellationToken: cancellationToken
        );

        if (existingPostedLocationId is not null)
        {
            return new PostedLocationAddResult(existingPostedLocationId.Value, WasCreated: false);
        }

        var postedLocationId = await AddForReleaseAsync(
            releaseId: releaseId,
            url: url,
            distributionSiteRegistrationId: distributionSiteRegistrationId,
            forumPostTemplateId: forumPostTemplateId,
            cancellationToken: cancellationToken
        );

        return new PostedLocationAddResult(postedLocationId, WasCreated: true);
    }

    public Task<int> AddForCollectionAsync(
        int releaseCollectionId,
        string url,
        int? distributionSiteRegistrationId = null,
        int? forumPostTemplateId = null,
        CancellationToken cancellationToken = default
    )
    {
        return AddAsync(
            postedLocation: new PostedLocation
            {
                ReleaseCollectionId = releaseCollectionId,
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
                ForumPostTemplateId = forumPostTemplateId,
            },
            url: url,
            cancellationToken: cancellationToken
        );
    }

    public async Task DeleteAsync(
        int postedLocationId,
        CancellationToken cancellationToken = default
    )
    {
        var postedLocation = await writeRepository.GetByIdAsync(
            postedLocationId: postedLocationId,
            cancellationToken: cancellationToken
        );

        writeRepository.Remove(postedLocation);
        await writeRepository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Deleted posted location {PostedLocationId} with URL {Url} of release {ReleaseId} / release collection {ReleaseCollectionId}",
            postedLocation.Id,
            postedLocation.Url,
            postedLocation.ReleaseId,
            postedLocation.ReleaseCollectionId
        );

        await DeleteForumPostingFailureOfPostedLocationAsync(postedLocation, cancellationToken);
    }

    private async Task<int> AddAsync(
        PostedLocation postedLocation,
        string url,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new ArgumentException("A posted location requires a URL.", nameof(url));
        }

        postedLocation.Url = url.Trim();
        postedLocation.CreatedAt = timeProvider.GetLocalNow();
        postedLocation.ContentUpdatedAt = postedLocation.CreatedAt;

        writeRepository.Add(postedLocation);
        await writeRepository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Added posted location {PostedLocationId} with URL {Url} of release {ReleaseId} / release collection {ReleaseCollectionId} on distribution site registration {DistributionSiteRegistrationId}",
            postedLocation.Id,
            postedLocation.Url,
            postedLocation.ReleaseId,
            postedLocation.ReleaseCollectionId,
            postedLocation.DistributionSiteRegistrationId
        );

        await DeleteForumPostingFailureOfPostedLocationAsync(postedLocation, cancellationToken);

        await LogManuallyAddedLocationAsync(postedLocation, cancellationToken);

        return postedLocation.Id;
    }

    private async Task LogManuallyAddedLocationAsync(
        PostedLocation postedLocation,
        CancellationToken cancellationToken
    )
    {
        var (entityName, distributionSiteRegistrationName) =
            await writeRepository.GetEntityNameAndSiteNameAsync(
                postedLocationId: postedLocation.Id,
                cancellationToken: cancellationToken
            );

        await activityRepository.AddAsync(
            entityType: postedLocation.ReleaseId is not null
                ? ForumPostTemplateType.Release
                : ForumPostTemplateType.ReleaseCollection,
            entityId: postedLocation.ReleaseId ?? postedLocation.ReleaseCollectionId!.Value,
            entityName: entityName,
            distributionSiteRegistrationId: postedLocation.DistributionSiteRegistrationId,
            distributionSiteRegistrationName: distributionSiteRegistrationName,
            kind: ForumPostingActivityKind.LocationAddedManually,
            trigger: ForumPostingActivityTrigger.User,
            url: postedLocation.Url,
            forumPostingRuleName: null,
            targetPath: null,
            errorMessage: null,
            cancellationToken: cancellationToken
        );
    }

    private async Task DeleteForumPostingFailureOfPostedLocationAsync(
        PostedLocation postedLocation,
        CancellationToken cancellationToken
    )
    {
        if (postedLocation.DistributionSiteRegistrationId is not { } distributionSiteRegistrationId)
        {
            return;
        }

        await writeRepository.DeleteForumPostingFailureAsync(
            releaseId: postedLocation.ReleaseId,
            releaseCollectionId: postedLocation.ReleaseCollectionId,
            distributionSiteRegistrationId: distributionSiteRegistrationId,
            cancellationToken: cancellationToken
        );
    }
}
