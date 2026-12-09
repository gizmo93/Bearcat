using System.Linq.Expressions;
using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Infrastructure.Database.Repositories;

internal static class PostQueueQueryableExtensions
{
    private static readonly Expression<
        Func<Release, bool>
    > ReleaseUploadsLinkCrypterContainersAndImagesAreComplete = r =>
        r.UploadConfigs.AsQueryable()
            .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
            .Where(uc => uc.CollectionUploadSlotId == null)
            .All(uc =>
                uc.Uploads.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                    .ThenByDescending(u => u.Id)
                    .Select(u => u.UploadState)
                    .FirstOrDefault() == UploadState.Completed
                && uc.LinkCrypters.Where(lc =>
                        lc.ContainerScope == LinkCrypterContainerScope.Release
                        && lc.LinkCrypterRegistration.IsActive
                    )
                    .All(lc =>
                        lc.LinkCrypterContainers.Any(c =>
                            c.State != LinkCrypterContainerState.UpdateFailed
                            && c.UploadId
                                == uc.Uploads.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                                    .ThenByDescending(u => u.Id)
                                    .Select(u => (int?)u.Id)
                                    .FirstOrDefault()
                        )
                    )
                && uc.LinkCrypters.Where(lc =>
                        lc.ContainerScope == LinkCrypterContainerScope.ReleaseAllHosters
                        && lc.LinkCrypterRegistration.IsActive
                    )
                    .All(lc =>
                        r.LinkCrypterContainers.Any(c =>
                            c.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                            && c.LinkCrypterRegistrationId == lc.LinkCrypterRegistrationId
                            && c.SourceUploads.Any(source =>
                                source.UploadId
                                == uc.Uploads.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                                    .ThenByDescending(u => u.Id)
                                    .Select(u => (int?)u.Id)
                                    .FirstOrDefault()
                            )
                        )
                    )
            )
        && r.ImageUploadConfigs.AsQueryable()
            .All(ImageUploadExpressions.ImageUploadConfigIsSettledForPosting)
        && !r
            .ImageUploadConfigs.AsQueryable()
            .Where(ImageUploadExpressions.ImageUploadConfigUploadsScreenshotsToActiveHoster)
            .Select(ic => ic.Release!)
            .Any(ReleaseScreenshotExpressions.ScreenshotGenerationIsPending);

    private static readonly Expression<
        Func<ReleaseCollection, bool>
    > ReleaseCollectionUploadsLinkCrypterContainersAndImagesAreComplete = c =>
        c.Releases.All(r =>
            r.UploadConfigs.AsQueryable()
                .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
                .Where(uc => uc.CollectionUploadSlotId != null)
                .All(uc =>
                    uc.Uploads.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                        .ThenByDescending(u => u.Id)
                        .Select(u => u.UploadState)
                        .FirstOrDefault() == UploadState.Completed
                    && uc.LinkCrypters.Where(lc =>
                            lc.ContainerScope == LinkCrypterContainerScope.ReleaseCollection
                            && lc.LinkCrypterRegistration.IsActive
                        )
                        .All(lc =>
                            uc.CollectionUploadSlot!.LinkCrypterContainers.Any(container =>
                                container.Scope == LinkCrypterContainerScope.ReleaseCollection
                                && container.LinkCrypterRegistrationId
                                    == lc.LinkCrypterRegistrationId
                                && container.SourceUploads.Any(source =>
                                    source.UploadId
                                    == uc.Uploads.OrderByDescending(u =>
                                            u.UploadedAt ?? u.CreatedAt
                                        )
                                        .ThenByDescending(u => u.Id)
                                        .Select(u => (int?)u.Id)
                                        .FirstOrDefault()
                                )
                            )
                        )
                )
        )
        && c.ImageUploadConfigs.AsQueryable()
            .All(ImageUploadExpressions.ImageUploadConfigIsSettledForPosting);

    private static Expression<
        Func<Release, bool>
    > BuildReleaseHasPostContentChangeNewerThanUploadsPostedAt(IBearcatReadDbContext dbRead)
    {
        return r =>
            r.UploadConfigs.AsQueryable()
                .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
                .Any(uc =>
                    uc.CollectionUploadSlotId == null
                    && uc.Uploads.Any(u =>
                        u.UploadState == UploadState.Completed && u.UploadedAt != null
                    )
                )
            && (
                r.UploadsPostedAt == null
                || r.UploadConfigs.Any(uc =>
                    uc.CollectionUploadSlotId == null
                    && uc.Uploads.Any(u =>
                        u.HosterRegistration!.IsActive
                        && u.UploadState == UploadState.Completed
                        && u.UploadedAt > r.UploadsPostedAt
                    )
                )
                || r.UploadConfigs.Any(uc =>
                    uc.CollectionUploadSlotId == null
                    && uc.LinkCrypters.Any(lc =>
                        lc.LinkCrypterContainers.Any(container =>
                            container.Scope == LinkCrypterContainerScope.Release
                            && container.LinkCrypterRegistration.IsActive
                            && container.State != LinkCrypterContainerState.CreationFailed
                            && container.CreatedAt > r.UploadsPostedAt
                        )
                    )
                )
                || dbRead.LinkCrypterRegistrations.Any(registration =>
                    registration.IsActive
                    && r.LinkCrypterContainers.Any(container =>
                        container.LinkCrypterRegistrationId == registration.Id
                        && container.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                        && container.State != LinkCrypterContainerState.CreationFailed
                        && container.CreatedAt > r.UploadsPostedAt
                    )
                )
                || r.ImageUploadConfigs.Any(ic =>
                    ic.ImageHosterRegistration.IsActive
                    && ic.ImageUploads.Any(iu =>
                        iu.UploadState == UploadState.Completed && iu.UploadedAt > r.UploadsPostedAt
                    )
                )
                || r.PostQueueRequeuedAt > r.UploadsPostedAt
            );
    }

    private static readonly Expression<
        Func<ReleaseCollection, bool>
    > ReleaseCollectionHasPostContentChangeNewerThanUploadsPostedAt = c =>
        c.Releases.Any(r =>
            r.UploadConfigs.AsQueryable()
                .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
                .Any(uc =>
                    uc.CollectionUploadSlotId != null
                    && uc.Uploads.Any(u =>
                        u.UploadState == UploadState.Completed && u.UploadedAt != null
                    )
                )
        )
        && (
            c.UploadsPostedAt == null
            || c.UploadSlots.Any(slot =>
                slot.UploadConfigs.Any(uc =>
                    uc.Uploads.Any(u =>
                        u.HosterRegistration!.IsActive
                        && u.UploadState == UploadState.Completed
                        && u.UploadedAt > c.UploadsPostedAt
                    )
                )
                || slot.LinkCrypterContainers.Any(container =>
                    container.Scope == LinkCrypterContainerScope.ReleaseCollection
                    && container.LinkCrypterRegistration.IsActive
                    && container.State != LinkCrypterContainerState.CreationFailed
                    && container.CreatedAt > c.UploadsPostedAt
                )
            )
            || c.ImageUploadConfigs.Any(ic =>
                ic.ImageHosterRegistration.IsActive
                && ic.ImageUploads.Any(iu =>
                    iu.UploadState == UploadState.Completed && iu.UploadedAt > c.UploadsPostedAt
                )
            )
            || c.PostQueueRequeuedAt > c.UploadsPostedAt
        );

    private static Expression<Func<Release, bool>> BuildReleaseIsReadyForPostQueue(
        IBearcatReadDbContext dbRead
    )
    {
        var hasPostContentChange = BuildReleaseHasPostContentChangeNewerThanUploadsPostedAt(dbRead);

        return Expression.Lambda<Func<Release, bool>>(
            Expression.AndAlso(
                hasPostContentChange.Body,
                Expression.Invoke(
                    ReleaseUploadsLinkCrypterContainersAndImagesAreComplete,
                    hasPostContentChange.Parameters
                )
            ),
            hasPostContentChange.Parameters
        );
    }

    extension(IQueryable<Release> releases)
    {
        public IQueryable<Release> WhereUploadsLinkCrypterContainersAndImagesAreComplete()
        {
            return releases.Where(ReleaseUploadsLinkCrypterContainersAndImagesAreComplete);
        }

        public IQueryable<Release> WhereReadyForPostQueue(IBearcatReadDbContext dbRead)
        {
            return releases.Where(BuildReleaseIsReadyForPostQueue(dbRead));
        }

        public IQueryable<Release> WhereNotReadyForPostQueue(IBearcatReadDbContext dbRead)
        {
            var isReadyForPostQueue = BuildReleaseIsReadyForPostQueue(dbRead);

            return releases.Where(
                Expression.Lambda<Func<Release, bool>>(
                    Expression.Not(isReadyForPostQueue.Body),
                    isReadyForPostQueue.Parameters
                )
            );
        }
    }

    extension(IQueryable<ReleaseCollection> releaseCollections)
    {
        public IQueryable<ReleaseCollection> WhereUploadsLinkCrypterContainersAndImagesAreComplete()
        {
            return releaseCollections.Where(
                ReleaseCollectionUploadsLinkCrypterContainersAndImagesAreComplete
            );
        }

        public IQueryable<ReleaseCollection> WhereReadyForPostQueue()
        {
            return releaseCollections
                .Where(ReleaseCollectionHasPostContentChangeNewerThanUploadsPostedAt)
                .Where(ReleaseCollectionUploadsLinkCrypterContainersAndImagesAreComplete);
        }
    }
}
