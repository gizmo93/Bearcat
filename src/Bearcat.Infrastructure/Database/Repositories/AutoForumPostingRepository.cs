using Bearcat.Abstractions.DistributionSite;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Infrastructure.Database.Repositories;

public class AutoForumPostingRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite,
    IDistributionSiteFactory distributionSiteFactory,
    TimeProvider timeProvider
) : IAutoForumPostingRepository
{
    public async Task<IReadOnlyList<AutoPostRegistration>> GetRegistrationsWithEnabledRulesAsync(
        CancellationToken cancellationToken = default
    )
    {
        var kindsByClassName = distributionSiteFactory
            .GetDistributionSites()
            .ToDictionary(
                distributionSite => distributionSite.ClassName,
                distributionSite => distributionSite.Kind
            );
        var knownClassNames = kindsByClassName.Keys.ToList();

        var registrations = await dbRead
            .DistributionSiteRegistrations.Where(registration =>
                registration.IsActive
                && knownClassNames.Contains(registration.DistributionSiteClassName)
                && registration.PostingRules.Any(rule => rule.IsEnabled)
            )
            .OrderBy(registration => registration.Name)
            .ThenBy(registration => registration.Id)
            .Select(registration => new
            {
                registration.Id,
                registration.Name,
                registration.DistributionSiteClassName,
                registration.EnableAutomaticPosting,
                registration.EnableAutomaticPostUpdates,
                registration.StripDotsForThreadSearch,
                registration.MinimumSecondsBetweenPosts,
            })
            .ToListAsync(cancellationToken);

        var registrationIds = registrations.Select(registration => registration.Id).ToList();
        var enabledRules = await dbRead
            .ForumPostingRules.Include(rule => rule.ForumPostTemplate)
            .Where(rule =>
                rule.IsEnabled && registrationIds.Contains(rule.DistributionSiteRegistrationId)
            )
            .OrderBy(rule => rule.SortOrder)
            .ThenBy(rule => rule.Id)
            .ToListAsync(cancellationToken);

        return registrations
            .Select(registration => new AutoPostRegistration(
                DistributionSiteRegistrationId: registration.Id,
                Name: registration.Name,
                Kind: kindsByClassName[registration.DistributionSiteClassName],
                EnableAutomaticPosting: registration.EnableAutomaticPosting,
                EnableAutomaticPostUpdates: registration.EnableAutomaticPostUpdates,
                StripDotsForThreadSearch: registration.StripDotsForThreadSearch,
                MinimumSecondsBetweenPosts: registration.MinimumSecondsBetweenPosts,
                EnabledRules: enabledRules
                    .Where(rule => rule.DistributionSiteRegistrationId == registration.Id)
                    .ToList()
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<int>> GetQueuedReleaseIdsAsync(
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.WhereReadyForPostQueue(dbRead)
            .OrderBy(release => release.Id)
            .Select(release => release.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetQueuedReleaseCollectionIdsAsync(
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .ReleaseCollections.WhereReadyForPostQueue()
            .OrderBy(collection => collection.Id)
            .Select(collection => collection.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Release>> GetReleasesForRoutingAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(release => releaseIds.Contains(release.Id))
            .Include(release => release.Classification)
            .Include(release => release.ReleaseGroup)
            .Include(release => release.Metadata)
            .Include(release => release.MediaFiles)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReleaseCollection>> GetReleaseCollectionsForRoutingAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .ReleaseCollections.Where(collection => releaseCollectionIds.Contains(collection.Id))
            .Include(collection => collection.ReleaseGroup)
            .Include(collection => collection.Releases)
                .ThenInclude(release => release.Classification)
            .Include(collection => collection.Releases)
                .ThenInclude(release => release.Metadata)
            .Include(collection => collection.Releases)
                .ThenInclude(release => release.MediaFiles)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AutoPostPostedLocation>> GetPostedLocationsAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        var postedLocations =
            entityType == ForumPostTemplateType.Release
                ? dbRead.PostedLocations.Where(location =>
                    location.ReleaseId != null && entityIds.Contains(location.ReleaseId.Value)
                )
                : dbRead.PostedLocations.Where(location =>
                    location.ReleaseCollectionId != null
                    && entityIds.Contains(location.ReleaseCollectionId.Value)
                );

        return await postedLocations
            .OrderBy(location => location.Id)
            .Select(location => new AutoPostPostedLocation(
                PostedLocationId: location.Id,
                EntityId: location.ReleaseId ?? location.ReleaseCollectionId!.Value,
                DistributionSiteRegistrationId: location.DistributionSiteRegistrationId,
                ForumPostTemplateId: location.ForumPostTemplateId,
                Url: location.Url,
                CreatedAt: location.CreatedAt,
                ContentUpdatedAt: location.ContentUpdatedAt
            ))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, DateTime>> GetLatestPostContentChangeTimesAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        var contentChanges =
            entityType == ForumPostTemplateType.Release
                ? GetReleasePostContentChanges(entityIds)
                : GetReleaseCollectionPostContentChanges(entityIds);

        var latestChangeTimes = await contentChanges
            .GroupBy(change => change.EntityId)
            .Select(group => new
            {
                EntityId = group.Key,
                ChangedAt = group.Max(change => change.ChangedAt),
            })
            .ToListAsync(cancellationToken);

        return latestChangeTimes.ToDictionary(entry => entry.EntityId, entry => entry.ChangedAt);
    }

    private IQueryable<PostContentChange> GetReleasePostContentChanges(
        IReadOnlyList<int> releaseIds
    )
    {
        var completedUploads = GetCompletedUploadsOfActiveHosters()
            .Where(upload =>
                upload.UploadConfig.CollectionUploadSlotId == null
                && releaseIds.Contains(upload.UploadConfig.ReleaseId)
            )
            .Select(upload => new PostContentChange
            {
                EntityId = upload.UploadConfig.ReleaseId,
                ChangedAt = upload.UploadedAt!.Value,
            });

        var containersPerUploadConfig = GetCreatedContainersOfActiveLinkCrypters()
            .Where(container =>
                container.Scope == LinkCrypterContainerScope.Release
                && container.UploadConfigLinkCrypter!.UploadConfig.CollectionUploadSlotId == null
                && releaseIds.Contains(container.UploadConfigLinkCrypter.UploadConfig.ReleaseId)
            )
            .Select(container => new PostContentChange
            {
                EntityId = container.UploadConfigLinkCrypter!.UploadConfig.ReleaseId,
                ChangedAt = container.CreatedAt,
            });

        var containersForAllHosters = GetCreatedContainersOfActiveLinkCrypters()
            .Where(container =>
                container.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                && container.ReleaseId != null
                && releaseIds.Contains(container.ReleaseId.Value)
            )
            .Select(container => new PostContentChange
            {
                EntityId = container.ReleaseId!.Value,
                ChangedAt = container.CreatedAt,
            });

        var completedImageUploads = GetCompletedImageUploadsOfActiveImageHosters()
            .Where(imageUpload =>
                imageUpload.ImageUploadConfig.ReleaseId != null
                && releaseIds.Contains(imageUpload.ImageUploadConfig.ReleaseId.Value)
            )
            .Select(imageUpload => new PostContentChange
            {
                EntityId = imageUpload.ImageUploadConfig.ReleaseId!.Value,
                ChangedAt = imageUpload.UploadedAt!.Value,
            });

        var postQueueRequeues = dbRead
            .Releases.Where(release =>
                release.PostQueueRequeuedAt != null && releaseIds.Contains(release.Id)
            )
            .Select(release => new PostContentChange
            {
                EntityId = release.Id,
                ChangedAt = release.PostQueueRequeuedAt!.Value,
            });

        return completedUploads
            .Concat(containersPerUploadConfig)
            .Concat(containersForAllHosters)
            .Concat(completedImageUploads)
            .Concat(postQueueRequeues);
    }

    private IQueryable<PostContentChange> GetReleaseCollectionPostContentChanges(
        IReadOnlyList<int> releaseCollectionIds
    )
    {
        var completedUploads = GetCompletedUploadsOfActiveHosters()
            .Where(upload =>
                upload.UploadConfig.CollectionUploadSlotId != null
                && releaseCollectionIds.Contains(
                    upload.UploadConfig.CollectionUploadSlot!.ReleaseCollectionId
                )
            )
            .Select(upload => new PostContentChange
            {
                EntityId = upload.UploadConfig.CollectionUploadSlot!.ReleaseCollectionId,
                ChangedAt = upload.UploadedAt!.Value,
            });

        var containers = GetCreatedContainersOfActiveLinkCrypters()
            .Where(container =>
                container.Scope == LinkCrypterContainerScope.ReleaseCollection
                && container.CollectionUploadSlotId != null
                && releaseCollectionIds.Contains(
                    container.CollectionUploadSlot!.ReleaseCollectionId
                )
            )
            .Select(container => new PostContentChange
            {
                EntityId = container.CollectionUploadSlot!.ReleaseCollectionId,
                ChangedAt = container.CreatedAt,
            });

        var completedImageUploads = GetCompletedImageUploadsOfActiveImageHosters()
            .Where(imageUpload =>
                imageUpload.ImageUploadConfig.ReleaseCollectionId != null
                && releaseCollectionIds.Contains(
                    imageUpload.ImageUploadConfig.ReleaseCollectionId.Value
                )
            )
            .Select(imageUpload => new PostContentChange
            {
                EntityId = imageUpload.ImageUploadConfig.ReleaseCollectionId!.Value,
                ChangedAt = imageUpload.UploadedAt!.Value,
            });

        var postQueueRequeues = dbRead
            .ReleaseCollections.Where(collection =>
                collection.PostQueueRequeuedAt != null
                && releaseCollectionIds.Contains(collection.Id)
            )
            .Select(collection => new PostContentChange
            {
                EntityId = collection.Id,
                ChangedAt = collection.PostQueueRequeuedAt!.Value,
            });

        return completedUploads
            .Concat(containers)
            .Concat(completedImageUploads)
            .Concat(postQueueRequeues);
    }

    private IQueryable<Upload> GetCompletedUploadsOfActiveHosters()
    {
        return dbRead.Uploads.Where(upload =>
            upload.HosterRegistration!.IsActive
            && upload.UploadState == UploadState.Completed
            && upload.UploadedAt != null
        );
    }

    private IQueryable<LinkCrypterContainer> GetCreatedContainersOfActiveLinkCrypters()
    {
        return dbRead.LinkCrypterContainers.Where(container =>
            container.LinkCrypterRegistration.IsActive
            && container.State != LinkCrypterContainerState.CreationFailed
        );
    }

    private IQueryable<ImageUpload> GetCompletedImageUploadsOfActiveImageHosters()
    {
        return dbRead.ImageUploads.Where(imageUpload =>
            imageUpload.ImageUploadConfig.ImageHosterRegistration.IsActive
            && imageUpload.UploadState == UploadState.Completed
            && imageUpload.UploadedAt != null
        );
    }

    public async Task<IReadOnlyList<ForumPostingFailure>> GetForumPostingFailuresAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        var failures =
            entityType == ForumPostTemplateType.Release
                ? dbRead.ForumPostingFailures.Where(failure =>
                    failure.ReleaseId != null && entityIds.Contains(failure.ReleaseId.Value)
                )
                : dbRead.ForumPostingFailures.Where(failure =>
                    failure.ReleaseCollectionId != null
                    && entityIds.Contains(failure.ReleaseCollectionId.Value)
                );

        return await failures.ToListAsync(cancellationToken);
    }

    public async Task SaveForumPostingFailureAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        int failedAttemptCount,
        DateTime? nextAttemptAt,
        string lastErrorMessage,
        ForumPostingFailureState state,
        CancellationToken cancellationToken = default
    )
    {
        var failure = await GetForumPostingFailuresOf(
                failures: dbWrite.ForumPostingFailures,
                entityType: entityType,
                entityId: entityId,
                distributionSiteRegistrationId: distributionSiteRegistrationId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (failure is null)
        {
            failure = new ForumPostingFailure
            {
                ReleaseId = entityType == ForumPostTemplateType.Release ? entityId : null,
                ReleaseCollectionId =
                    entityType == ForumPostTemplateType.ReleaseCollection ? entityId : null,
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
            };

            dbWrite.Add(failure);
        }

        failure.FailedAttemptCount = failedAttemptCount;
        failure.NextAttemptAt = nextAttemptAt;
        failure.LastErrorMessage = lastErrorMessage;
        failure.State = state;

        await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteForumPostingFailureAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        await GetForumPostingFailuresOf(
                failures: dbWrite.ForumPostingFailures,
                entityType: entityType,
                entityId: entityId,
                distributionSiteRegistrationId: distributionSiteRegistrationId
            )
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<AutoPostUpdateTarget> GetUpdateTargetAsync(
        int postedLocationId,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .PostedLocations.Where(location =>
                location.Id == postedLocationId && location.DistributionSiteRegistrationId != null
            )
            .Select(location => new AutoPostUpdateTarget(
                PostedLocationId: location.Id,
                EntityType: location.ReleaseId != null
                    ? ForumPostTemplateType.Release
                    : ForumPostTemplateType.ReleaseCollection,
                EntityId: location.ReleaseId ?? location.ReleaseCollectionId!.Value,
                EntityName: location.ReleaseId != null
                    ? location.Release!.Name
                    : location.ReleaseCollection!.Name,
                DistributionSiteRegistrationId: location.DistributionSiteRegistrationId!.Value,
                DistributionSiteRegistrationName: location.DistributionSiteRegistration!.Name,
                PostedUrl: location.Url,
                ForumPostTemplateId: location.ForumPostTemplateId
            ))
            .FirstAsync(cancellationToken);
    }

    public async Task RecordPostedLocationAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        string url,
        int forumPostTemplateId,
        CancellationToken cancellationToken = default
    )
    {
        var trimmedUrl = url.Trim();
        var now = timeProvider.GetLocalNow();

        dbWrite.Add(
            new PostedLocation
            {
                ReleaseId = entityType == ForumPostTemplateType.Release ? entityId : null,
                ReleaseCollectionId =
                    entityType == ForumPostTemplateType.ReleaseCollection ? entityId : null,
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
                ForumPostTemplateId = forumPostTemplateId,
                Url = trimmedUrl,
                CreatedAt = now,
                ContentUpdatedAt = now,
            }
        );

        await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkPostedLocationUpdatedAsync(
        int postedLocationId,
        string url,
        int forumPostTemplateId,
        CancellationToken cancellationToken = default
    )
    {
        var postedLocation = await dbWrite.PostedLocations.FirstAsync(
            location => location.Id == postedLocationId,
            cancellationToken
        );

        postedLocation.Url = url.Trim();
        postedLocation.ForumPostTemplateId = forumPostTemplateId;
        postedLocation.ContentUpdatedAt = timeProvider.GetLocalNow();

        await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkUploadsPostedAsync(
        ForumPostTemplateType entityType,
        int entityId,
        CancellationToken cancellationToken = default
    )
    {
        var now = timeProvider.GetLocalNow();

        if (entityType == ForumPostTemplateType.Release)
        {
            var release = await dbWrite.Releases.FirstAsync(
                candidate => candidate.Id == entityId,
                cancellationToken
            );
            release.UploadsPostedAt = now;
        }
        else
        {
            var collection = await dbWrite.ReleaseCollections.FirstAsync(
                candidate => candidate.Id == entityId,
                cancellationToken
            );
            collection.UploadsPostedAt = now;
        }

        await dbWrite.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<ForumPostingFailure> GetForumPostingFailuresOf(
        IQueryable<ForumPostingFailure> failures,
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId
    )
    {
        var failuresOfRegistration = failures.Where(failure =>
            failure.DistributionSiteRegistrationId == distributionSiteRegistrationId
        );

        return entityType == ForumPostTemplateType.Release
            ? failuresOfRegistration.Where(failure => failure.ReleaseId == entityId)
            : failuresOfRegistration.Where(failure => failure.ReleaseCollectionId == entityId);
    }

    private sealed class PostContentChange
    {
        public int EntityId { get; init; }

        public DateTime ChangedAt { get; init; }
    }
}
