using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.UseCases.Dashboard.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class DashboardReadRepository(IBearcatReadDbContext dbRead) : IDashboardReadRepository
{
    public async Task<IReadOnlyList<UploadDayReadModel>> GetUploadsPerDayAsync(
        DateOnly? uploadedFrom = null,
        DateOnly? uploadedTo = null,
        CancellationToken cancellationToken = default
    )
    {
        var uploadsQuery = dbRead.Uploads.Where(upload => upload.UploadedAt != null);

        if (uploadedFrom is not null)
        {
            var from = uploadedFrom.Value.ToDateTime(TimeOnly.MinValue);
            uploadsQuery = uploadsQuery.Where(upload => upload.UploadedAt >= from);
        }

        if (uploadedTo is not null)
        {
            var toExclusive = uploadedTo.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            uploadsQuery = uploadsQuery.Where(upload => upload.UploadedAt < toExclusive);
        }

        var uploads = await uploadsQuery
            .GroupBy(upload => new
            {
                Day = upload.UploadedAt!.Value.Date,
                upload.HosterRegistration!.Name,
            })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.Name,
                UploadCount = group.Count(),
            })
            .OrderBy(upload => upload.Day)
            .ThenBy(upload => upload.Name)
            .ToListAsync(cancellationToken);

        return uploads
            .Select(upload => new UploadDayReadModel(
                DateOnly.FromDateTime(upload.Day),
                upload.Name,
                upload.UploadCount
            ))
            .ToList();
    }

    public async Task<ReleaseOnlineStateSummaryReadModel> GetReleaseOnlineStateSummaryAsync(
        CancellationToken cancellationToken = default
    )
    {
        var releaseCountPerOnlineState = await dbRead
            .Releases.GroupBy(release => release.OnlineState)
            .Select(group => new { OnlineState = group.Key, ReleaseCount = group.Count() })
            .OrderBy(count => count.OnlineState)
            .ToListAsync(cancellationToken);

        var counts = releaseCountPerOnlineState
            .Select(count => new ReleaseOnlineStateCountReadModel(
                count.OnlineState,
                count.ReleaseCount
            ))
            .ToList();

        return new ReleaseOnlineStateSummaryReadModel(
            counts.Sum(count => count.ReleaseCount),
            counts
        );
    }

    public async Task<IReadOnlyList<UploadVolumeDayReadModel>> GetUploadVolumePerDayAsync(
        DateOnly? uploadedFrom = null,
        DateOnly? uploadedTo = null,
        CancellationToken cancellationToken = default
    )
    {
        var filesQuery = dbRead.UploadedFiles.Where(file =>
            file.Upload.UploadedAt != null && file.SizeBytes != null
        );

        if (uploadedFrom is not null)
        {
            var from = uploadedFrom.Value.ToDateTime(TimeOnly.MinValue);
            filesQuery = filesQuery.Where(file => file.Upload.UploadedAt >= from);
        }

        if (uploadedTo is not null)
        {
            var toExclusive = uploadedTo.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            filesQuery = filesQuery.Where(file => file.Upload.UploadedAt < toExclusive);
        }

        var volumes = await filesQuery
            .GroupBy(file => file.Upload.UploadedAt!.Value.Date)
            .Select(group => new
            {
                Day = group.Key,
                TotalBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .OrderBy(entry => entry.Day)
            .ToListAsync(cancellationToken);

        return volumes
            .Select(entry => new UploadVolumeDayReadModel(
                DateOnly.FromDateTime(entry.Day),
                entry.TotalBytes
            ))
            .ToList();
    }

    public async Task<
        IReadOnlyList<HosterOnlineVolumeReadModel>
    > GetCurrentOnlineVolumeByHosterAsync(CancellationToken cancellationToken = default)
    {
        var rows = await dbRead
            .UploadedFiles.Where(file =>
                file.Upload.UploadState == UploadState.Completed
                && (
                    file.Upload.OnlineState == OnlineState.Online
                    || file.Upload.OnlineState == OnlineState.PartiallyOnline
                )
                && file.Upload.HosterRegistrationId != null
                && file.OnlineState == OnlineState.Online
                && file.SizeBytes != null
            )
            .GroupBy(file => new
            {
                HosterRegistrationId = file.Upload.HosterRegistrationId!.Value,
                HosterName = file.Upload.HosterRegistration!.Name,
            })
            .Select(group => new
            {
                group.Key.HosterRegistrationId,
                group.Key.HosterName,
                OnlineBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .OrderByDescending(entry => entry.OnlineBytes)
            .ThenBy(entry => entry.HosterName)
            .ToListAsync(cancellationToken);

        return rows.Where(entry => entry.OnlineBytes > 0)
            .Select(entry => new HosterOnlineVolumeReadModel(
                entry.HosterRegistrationId,
                entry.HosterName,
                entry.OnlineBytes
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<UploadOutcomeDayReadModel>> GetUploadOutcomesPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    )
    {
        var completedWithUploadedAtQuery = dbRead.Uploads.Where(upload =>
            upload.UploadState == UploadState.Completed && upload.UploadedAt != null
        );
        var createdAtOutcomesQuery = dbRead.Uploads.Where(upload =>
            upload.UploadState == UploadState.Failed
            || upload.UploadState == UploadState.Canceled
            || (upload.UploadState == UploadState.Completed && upload.UploadedAt == null)
        );

        if (from is not null)
        {
            var fromDateTime = from.Value.ToDateTime(TimeOnly.MinValue);
            completedWithUploadedAtQuery = completedWithUploadedAtQuery.Where(upload =>
                upload.UploadedAt >= fromDateTime
            );
            createdAtOutcomesQuery = createdAtOutcomesQuery.Where(upload =>
                upload.CreatedAt >= fromDateTime
            );
        }

        if (to is not null)
        {
            var toExclusive = to.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            completedWithUploadedAtQuery = completedWithUploadedAtQuery.Where(upload =>
                upload.UploadedAt < toExclusive
            );
            createdAtOutcomesQuery = createdAtOutcomesQuery.Where(upload =>
                upload.CreatedAt < toExclusive
            );
        }

        var completedCounts = await completedWithUploadedAtQuery
            .GroupBy(upload => upload.UploadedAt!.Value.Date)
            .Select(group => new { Day = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var createdAtCounts = await createdAtOutcomesQuery
            .GroupBy(upload => new { Day = upload.CreatedAt.Date, upload.UploadState })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.UploadState,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        var countsByDay = new Dictionary<DateOnly, (int Completed, int Failed, int Canceled)>();

        foreach (var entry in completedCounts)
        {
            var day = DateOnly.FromDateTime(entry.Day);
            var current = countsByDay.GetValueOrDefault(day);
            countsByDay[day] = (current.Completed + entry.Count, current.Failed, current.Canceled);
        }

        foreach (var entry in createdAtCounts)
        {
            var day = DateOnly.FromDateTime(entry.Day);
            var current = countsByDay.GetValueOrDefault(day);
            countsByDay[day] = entry.UploadState switch
            {
                UploadState.Completed => (
                    current.Completed + entry.Count,
                    current.Failed,
                    current.Canceled
                ),
                UploadState.Failed => (
                    current.Completed,
                    current.Failed + entry.Count,
                    current.Canceled
                ),
                UploadState.Canceled => (
                    current.Completed,
                    current.Failed,
                    current.Canceled + entry.Count
                ),
                _ => current,
            };
        }

        return countsByDay
            .OrderBy(entry => entry.Key)
            .Select(entry => new UploadOutcomeDayReadModel(
                entry.Key,
                entry.Value.Completed,
                entry.Value.Failed,
                entry.Value.Canceled
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<HosterHealthReadModel>> GetHosterHealthAsync(
        CancellationToken cancellationToken = default
    )
    {
        var hosters = await dbRead
            .HosterRegistrations.Select(hoster => new
            {
                hoster.Id,
                hoster.Name,
                hoster.IsActive,
                hoster.RequiresCaptchaVerification,
                hoster.HasUnreadableSecrets,
            })
            .ToListAsync(cancellationToken);

        var directConfigStateCounts = await dbRead
            .UploadConfigs.Where(uc =>
                uc.HosterRegistrationId != null
                && uc.Uploads.Any(upload => upload.UploadState == UploadState.Completed)
            )
            .Select(uc => new
            {
                HosterRegistrationId = uc.HosterRegistrationId!.Value,
                OnlineState = uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.Online
                )
                    ? OnlineState.Online
                : uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.PartiallyOnline
                )
                    ? OnlineState.PartiallyOnline
                : uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.Offline
                )
                    ? OnlineState.Offline
                : OnlineState.Unknown,
            })
            .GroupBy(entry => new { entry.HosterRegistrationId, entry.OnlineState })
            .Select(group => new
            {
                group.Key.HosterRegistrationId,
                group.Key.OnlineState,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        var poolConfigStateCounts = await dbRead
            .UploadConfigs.Where(uc =>
                uc.HosterRegistrationId == null
                && uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.HosterRegistrationId != null
                )
            )
            .Select(uc => new
            {
                HosterRegistrationId = uc
                    .Uploads.Where(upload =>
                        upload.UploadState == UploadState.Completed
                        && upload.HosterRegistrationId != null
                    )
                    .OrderByDescending(upload =>
                        upload.OnlineState == OnlineState.Online ? 3
                        : upload.OnlineState == OnlineState.PartiallyOnline ? 2
                        : upload.OnlineState == OnlineState.Offline ? 1
                        : 0
                    )
                    .ThenByDescending(upload => upload.UploadedAt != null ? 1 : 0)
                    .ThenByDescending(upload => upload.UploadedAt)
                    .ThenByDescending(upload => upload.Id)
                    .Select(upload => upload.HosterRegistrationId)
                    .FirstOrDefault(),
                OnlineState = uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.Online
                )
                    ? OnlineState.Online
                : uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.PartiallyOnline
                )
                    ? OnlineState.PartiallyOnline
                : uc.Uploads.Any(upload =>
                    upload.UploadState == UploadState.Completed
                    && upload.OnlineState == OnlineState.Offline
                )
                    ? OnlineState.Offline
                : OnlineState.Unknown,
            })
            .Where(entry => entry.HosterRegistrationId != null)
            .GroupBy(entry => new
            {
                HosterRegistrationId = entry.HosterRegistrationId!.Value,
                entry.OnlineState,
            })
            .Select(group => new
            {
                group.Key.HosterRegistrationId,
                group.Key.OnlineState,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        var completedCountsByHoster = directConfigStateCounts
            .Concat(poolConfigStateCounts)
            .GroupBy(entry => entry.HosterRegistrationId)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .GroupBy(entry => entry.OnlineState)
                        .ToDictionary(
                            stateGroup => stateGroup.Key,
                            stateGroup => stateGroup.Sum(entry => entry.Count)
                        )
            );

        var failedCountsByHoster = await dbRead
            .Uploads.Where(upload =>
                upload.UploadState == UploadState.Failed && upload.HosterRegistrationId != null
            )
            .GroupBy(upload => upload.HosterRegistrationId!.Value)
            .Select(group => new { HosterRegistrationId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(
                entry => entry.HosterRegistrationId,
                entry => entry.Count,
                cancellationToken
            );

        return hosters
            .Select(hoster =>
            {
                completedCountsByHoster.TryGetValue(hoster.Id, out var stateCounts);

                return new HosterHealthReadModel(
                    hoster.Id,
                    hoster.Name,
                    hoster.IsActive,
                    hoster.RequiresCaptchaVerification,
                    hoster.HasUnreadableSecrets,
                    stateCounts?.GetValueOrDefault(OnlineState.Online) ?? 0,
                    stateCounts?.GetValueOrDefault(OnlineState.PartiallyOnline) ?? 0,
                    stateCounts?.GetValueOrDefault(OnlineState.Offline) ?? 0,
                    stateCounts?.GetValueOrDefault(OnlineState.Unknown) ?? 0,
                    failedCountsByHoster.GetValueOrDefault(hoster.Id)
                );
            })
            .OrderByDescending(hoster =>
                hoster.OnlineCount
                + hoster.PartiallyOnlineCount
                + hoster.OfflineCount
                + hoster.UnknownCount
            )
            .ThenBy(hoster => hoster.HosterName)
            .ToList();
    }

    public async Task<ReleaseDistributionReadModel> GetReleaseDistributionAsync(
        CancellationToken cancellationToken = default
    )
    {
        var totalCollectionCount = await dbRead.ReleaseCollections.CountAsync(cancellationToken);

        var byContentType = await dbRead
            .Releases.GroupBy(release => release.ReleaseContentType)
            .Select(group => new { ContentType = group.Key, ReleaseCount = group.Count() })
            .OrderByDescending(entry => entry.ReleaseCount)
            .ThenBy(entry => entry.ContentType)
            .ToListAsync(cancellationToken);

        var byReleaseGroup = await dbRead
            .Releases.GroupBy(release => new { release.ReleaseGroupId, release.ReleaseGroup.Name })
            .Select(group => new
            {
                group.Key.ReleaseGroupId,
                group.Key.Name,
                ReleaseCount = group.Count(),
            })
            .OrderByDescending(entry => entry.ReleaseCount)
            .ThenBy(entry => entry.Name)
            .ToListAsync(cancellationToken);

        return new ReleaseDistributionReadModel(
            totalCollectionCount,
            byContentType
                .Select(entry => new ReleaseContentTypeCountReadModel(
                    entry.ContentType,
                    entry.ReleaseCount
                ))
                .ToList(),
            byReleaseGroup
                .Select(entry => new ReleaseGroupCountReadModel(
                    entry.ReleaseGroupId,
                    entry.Name,
                    entry.ReleaseCount
                ))
                .ToList()
        );
    }

    public async Task<IReadOnlyList<ReleaseCreatedDayReadModel>> GetReleasesCreatedPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    )
    {
        var releasesQuery = dbRead.Releases.AsQueryable();

        if (from is not null)
        {
            var fromDateTime = from.Value.ToDateTime(TimeOnly.MinValue);
            releasesQuery = releasesQuery.Where(release => release.CreatedAt >= fromDateTime);
        }

        if (to is not null)
        {
            var toExclusive = to.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            releasesQuery = releasesQuery.Where(release => release.CreatedAt < toExclusive);
        }

        var releases = await releasesQuery
            .GroupBy(release => release.CreatedAt.Date)
            .Select(group => new { Day = group.Key, ReleaseCount = group.Count() })
            .OrderBy(entry => entry.Day)
            .ToListAsync(cancellationToken);

        return releases
            .Select(entry => new ReleaseCreatedDayReadModel(
                DateOnly.FromDateTime(entry.Day),
                entry.ReleaseCount
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<TopReleaseReadModel>> GetTopReleasesByDownloadsAsync(
        int limit = 8,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(release => release.DownloadCount > 0)
            .OrderByDescending(release => release.DownloadCount)
            .ThenByDescending(release => release.CreatedAt)
            .Take(limit)
            .Select(release => new TopReleaseReadModel(
                release.Id,
                release.Name,
                release.ReleaseContentType,
                release.OnlineState,
                release.DownloadCount,
                release.CreatedAt
            ))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PostingActivityDayReadModel>> GetPostingActivityPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    )
    {
        var activitiesQuery = dbRead.ForumPostingActivities.Where(activity =>
            activity.Kind == ForumPostingActivityKind.Posted
            || activity.Kind == ForumPostingActivityKind.Updated
            || activity.Kind == ForumPostingActivityKind.PostFailed
            || activity.Kind == ForumPostingActivityKind.UpdateFailed
            || activity.Kind == ForumPostingActivityKind.ThreadSelectionNeeded
        );

        if (from is not null)
        {
            var fromDateTime = from.Value.ToDateTime(TimeOnly.MinValue);
            activitiesQuery = activitiesQuery.Where(activity =>
                activity.OccurredAt >= fromDateTime
            );
        }

        if (to is not null)
        {
            var toExclusive = to.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            activitiesQuery = activitiesQuery.Where(activity => activity.OccurredAt < toExclusive);
        }

        var activities = await activitiesQuery
            .GroupBy(activity => new { Day = activity.OccurredAt.Date, activity.Kind })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.Kind,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        return activities
            .GroupBy(entry => DateOnly.FromDateTime(entry.Day))
            .OrderBy(group => group.Key)
            .Select(group => new PostingActivityDayReadModel(
                group.Key,
                group.Where(e => e.Kind == ForumPostingActivityKind.Posted).Sum(e => e.Count),
                group.Where(e => e.Kind == ForumPostingActivityKind.Updated).Sum(e => e.Count),
                group
                    .Where(e =>
                        e.Kind == ForumPostingActivityKind.PostFailed
                        || e.Kind == ForumPostingActivityKind.UpdateFailed
                    )
                    .Sum(e => e.Count),
                group
                    .Where(e => e.Kind == ForumPostingActivityKind.ThreadSelectionNeeded)
                    .Sum(e => e.Count)
            ))
            .ToList();
    }

    public async Task<
        IReadOnlyList<RecentPostingActivityReadModel>
    > GetRecentPostingActivitiesAsync(int limit = 8, CancellationToken cancellationToken = default)
    {
        return await dbRead
            .ForumPostingActivities.OrderByDescending(activity => activity.OccurredAt)
            .ThenByDescending(activity => activity.Id)
            .Take(limit)
            .Select(activity => new RecentPostingActivityReadModel(
                activity.Id,
                activity.OccurredAt,
                activity.ReleaseId,
                activity.ReleaseCollectionId,
                activity.EntityName,
                activity.DistributionSiteRegistrationName,
                activity.Kind,
                activity.Url,
                activity.ErrorMessage
            ))
            .ToListAsync(cancellationToken);
    }

    public async Task<DashboardAttentionSummaryReadModel> GetAttentionSummaryAsync(
        CancellationToken cancellationToken = default
    )
    {
        var failedUploadCount = await dbRead.Uploads.CountAsync(
            upload => upload.UploadState == UploadState.Failed,
            cancellationToken
        );

        var failedArchiveCount = await dbRead.Archives.CountAsync(
            archive => archive.ArchiveState == ArchiveState.CreationFailed,
            cancellationToken
        );

        var failedLinkCrypterContainerCount = await dbRead.LinkCrypterContainers.CountAsync(
            container =>
                container.State == LinkCrypterContainerState.CreationFailed
                || container.State == LinkCrypterContainerState.UpdateFailed,
            cancellationToken
        );

        var totalLinkCrypterContainerCount = await dbRead.LinkCrypterContainers.CountAsync(
            cancellationToken
        );

        var activeForumPostingFailureCount = await dbRead.ForumPostingFailures.CountAsync(
            cancellationToken
        );

        var failedQualityGateReleaseCount = await dbRead.Releases.CountAsync(
            release => release.QualityGateState == QualityGateState.Failed,
            cancellationToken
        );

        var captchaRequiredHosterCount = await dbRead.HosterRegistrations.CountAsync(
            hoster => hoster.IsActive && hoster.RequiresCaptchaVerification,
            cancellationToken
        );

        var unreadableSecretsHosterCount = await dbRead.HosterRegistrations.CountAsync(
            hoster => hoster.HasUnreadableSecrets,
            cancellationToken
        );

        var failedBackgroundTaskCount = await dbRead.BackgroundTaskStates.CountAsync(
            task => task.LastExecutionStatus == BackgroundTaskExecutionStatus.Error,
            cancellationToken
        );

        var enabledBackgroundTaskCount = await dbRead.BackgroundTaskStates.CountAsync(
            task => task.IsEnabled,
            cancellationToken
        );

        var totalBackgroundTaskCount = await dbRead.BackgroundTaskStates.CountAsync(
            cancellationToken
        );

        var failedRemoteSourceDownloadCount = await dbRead.RemoteSourceDownloads.CountAsync(
            download => download.State == RemoteSourceDownloadState.Failed,
            cancellationToken
        );

        var completedRemoteSourceDownloads = dbRead.RemoteSourceDownloads.Where(download =>
            download.State == RemoteSourceDownloadState.Downloaded
            || download.State == RemoteSourceDownloadState.ReleaseCreated
        );

        var completedRemoteSourceDownloadCount = await completedRemoteSourceDownloads.CountAsync(
            cancellationToken
        );

        var completedRemoteSourceDownloadTotalBytes = await completedRemoteSourceDownloads.SumAsync(
            download => (long?)download.TotalBytes,
            cancellationToken
        ) ?? 0L;

        return new DashboardAttentionSummaryReadModel(
            failedUploadCount,
            failedArchiveCount,
            failedLinkCrypterContainerCount,
            totalLinkCrypterContainerCount,
            activeForumPostingFailureCount,
            failedQualityGateReleaseCount,
            captchaRequiredHosterCount,
            unreadableSecretsHosterCount,
            failedBackgroundTaskCount,
            enabledBackgroundTaskCount,
            totalBackgroundTaskCount,
            failedRemoteSourceDownloadCount,
            completedRemoteSourceDownloadCount,
            completedRemoteSourceDownloadTotalBytes
        );
    }
}
