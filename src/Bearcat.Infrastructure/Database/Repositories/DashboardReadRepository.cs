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

    public async Task<IReadOnlyList<OnlineVolumeDayReadModel>> GetOnlineVolumeOverTimeAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default
    )
    {
        var eligibleFilesQuery = dbRead.UploadedFiles.Where(file =>
            file.Upload.UploadState == UploadState.Completed
            && file.Upload.UploadedAt != null
            && file.SizeBytes != null
            && (file.OnlineState == OnlineState.Online || file.OnlineState == OnlineState.Offline)
        );

        var additions = await eligibleFilesQuery
            .GroupBy(file => file.Upload.UploadedAt!.Value.Date)
            .Select(group => new
            {
                Day = group.Key,
                AddedBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .ToListAsync(cancellationToken);

        if (additions.Count == 0)
        {
            return [];
        }

        var removals = await eligibleFilesQuery
            .Where(file => file.OnlineState == OnlineState.Offline)
            .GroupBy(file => new
            {
                UploadedDay = file.Upload.UploadedAt!.Value.Date,
                UploadOnlineState = file.Upload.OnlineState,
                FullyOfflineDay = file.Upload.FullyOfflineSince != null
                    ? file.Upload.FullyOfflineSince.Value.Date
                    : (DateTime?)null,
                NotFullyOnlineDay = file.Upload.NotFullyOnlineSince != null
                    ? file.Upload.NotFullyOnlineSince.Value.Date
                    : (DateTime?)null,
                CheckedDay = file.CheckedAt != null ? file.CheckedAt.Value.Date : (DateTime?)null,
            })
            .Select(group => new
            {
                group.Key.UploadedDay,
                group.Key.UploadOnlineState,
                group.Key.FullyOfflineDay,
                group.Key.NotFullyOnlineDay,
                group.Key.CheckedDay,
                RemovedBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .ToListAsync(cancellationToken);

        var deltas = new Dictionary<DateOnly, long>();

        foreach (var addition in additions)
        {
            var day = DateOnly.FromDateTime(addition.Day);
            deltas[day] = deltas.GetValueOrDefault(day) + addition.AddedBytes;
        }

        foreach (var removal in removals)
        {
            var offlineDateTime =
                removal.UploadOnlineState == OnlineState.Offline
                    ? removal.FullyOfflineDay ?? removal.NotFullyOnlineDay ?? removal.CheckedDay
                    : removal.NotFullyOnlineDay ?? removal.CheckedDay;

            var uploadedDay = DateOnly.FromDateTime(removal.UploadedDay);
            var offlineDay = offlineDateTime is null
                ? uploadedDay
                : DateOnly.FromDateTime(offlineDateTime.Value);

            if (offlineDay < uploadedDay)
            {
                offlineDay = uploadedDay;
            }

            deltas[offlineDay] = deltas.GetValueOrDefault(offlineDay) - removal.RemovedBytes;
        }

        var earliestDay = deltas.Keys.Min();
        var latestDataDay = deltas.Keys.Max();
        var upperBound = asOfDate ?? latestDataDay;
        var endDay = to is not null && to.Value < upperBound ? to.Value : upperBound;
        var startDay = from ?? earliestDay;

        if (startDay > endDay)
        {
            return [];
        }

        var runningBytes = 0L;
        foreach (
            var entry in deltas.Where(entry => entry.Key < startDay).OrderBy(entry => entry.Key)
        )
        {
            runningBytes = Math.Max(0L, runningBytes + entry.Value);
        }

        var series = new List<OnlineVolumeDayReadModel>(endDay.DayNumber - startDay.DayNumber + 1);
        for (var day = startDay; day <= endDay; day = day.AddDays(1))
        {
            if (deltas.TryGetValue(day, out var delta))
            {
                runningBytes = Math.Max(0L, runningBytes + delta);
            }

            series.Add(new OnlineVolumeDayReadModel(day, runningBytes));
        }

        return series;
    }

    public async Task<
        IReadOnlyList<OnlineVolumeByHosterDayReadModel>
    > GetOnlineVolumeOverTimeByHosterAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default
    )
    {
        var eligibleFilesQuery = dbRead.UploadedFiles.Where(file =>
            file.Upload.UploadState == UploadState.Completed
            && file.Upload.UploadedAt != null
            && file.Upload.HosterRegistration != null
            && file.SizeBytes != null
            && (file.OnlineState == OnlineState.Online || file.OnlineState == OnlineState.Offline)
        );

        var additions = await eligibleFilesQuery
            .GroupBy(file => new
            {
                Day = file.Upload.UploadedAt!.Value.Date,
                HosterName = file.Upload.HosterRegistration!.Name,
            })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.HosterName,
                AddedBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .ToListAsync(cancellationToken);

        if (additions.Count == 0)
        {
            return [];
        }

        var removals = await eligibleFilesQuery
            .Where(file => file.OnlineState == OnlineState.Offline)
            .GroupBy(file => new
            {
                HosterName = file.Upload.HosterRegistration!.Name,
                UploadedDay = file.Upload.UploadedAt!.Value.Date,
                UploadOnlineState = file.Upload.OnlineState,
                FullyOfflineDay = file.Upload.FullyOfflineSince != null
                    ? file.Upload.FullyOfflineSince.Value.Date
                    : (DateTime?)null,
                NotFullyOnlineDay = file.Upload.NotFullyOnlineSince != null
                    ? file.Upload.NotFullyOnlineSince.Value.Date
                    : (DateTime?)null,
                CheckedDay = file.CheckedAt != null ? file.CheckedAt.Value.Date : (DateTime?)null,
            })
            .Select(group => new
            {
                group.Key.HosterName,
                group.Key.UploadedDay,
                group.Key.UploadOnlineState,
                group.Key.FullyOfflineDay,
                group.Key.NotFullyOnlineDay,
                group.Key.CheckedDay,
                RemovedBytes = group.Sum(file => file.SizeBytes ?? 0L),
            })
            .ToListAsync(cancellationToken);

        var deltasByHoster = new Dictionary<string, Dictionary<DateOnly, long>>(
            StringComparer.Ordinal
        );
        var earliestDay = DateOnly.MaxValue;
        var latestDataDay = DateOnly.MinValue;

        foreach (var addition in additions)
        {
            var day = DateOnly.FromDateTime(addition.Day);
            if (!deltasByHoster.TryGetValue(addition.HosterName, out var hosterDeltas))
            {
                hosterDeltas = new Dictionary<DateOnly, long>();
                deltasByHoster[addition.HosterName] = hosterDeltas;
            }

            hosterDeltas[day] = hosterDeltas.GetValueOrDefault(day) + addition.AddedBytes;

            if (day < earliestDay)
            {
                earliestDay = day;
            }

            if (day > latestDataDay)
            {
                latestDataDay = day;
            }
        }

        foreach (var removal in removals)
        {
            var offlineDateTime =
                removal.UploadOnlineState == OnlineState.Offline
                    ? removal.FullyOfflineDay ?? removal.NotFullyOnlineDay ?? removal.CheckedDay
                    : removal.NotFullyOnlineDay ?? removal.CheckedDay;

            var uploadedDay = DateOnly.FromDateTime(removal.UploadedDay);
            var offlineDay = offlineDateTime is null
                ? uploadedDay
                : DateOnly.FromDateTime(offlineDateTime.Value);

            if (offlineDay < uploadedDay)
            {
                offlineDay = uploadedDay;
            }

            if (!deltasByHoster.TryGetValue(removal.HosterName, out var hosterDeltas))
            {
                hosterDeltas = new Dictionary<DateOnly, long>();
                deltasByHoster[removal.HosterName] = hosterDeltas;
            }

            hosterDeltas[offlineDay] =
                hosterDeltas.GetValueOrDefault(offlineDay) - removal.RemovedBytes;

            if (offlineDay < earliestDay)
            {
                earliestDay = offlineDay;
            }

            if (offlineDay > latestDataDay)
            {
                latestDataDay = offlineDay;
            }
        }

        var upperBound = asOfDate ?? latestDataDay;
        var endDay = to is not null && to.Value < upperBound ? to.Value : upperBound;
        var startDay = from ?? earliestDay;

        if (startDay > endDay)
        {
            return [];
        }

        var orderedHosters = deltasByHoster
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                var runningBytes = 0L;
                foreach (
                    var deltaEntry in entry
                        .Value.Where(delta => delta.Key < startDay)
                        .OrderBy(delta => delta.Key)
                )
                {
                    runningBytes = Math.Max(0L, runningBytes + deltaEntry.Value);
                }

                return (HosterName: entry.Key, Deltas: entry.Value, RunningBytes: runningBytes);
            })
            .ToArray();

        var dayCount = endDay.DayNumber - startDay.DayNumber + 1;
        var series = new List<OnlineVolumeByHosterDayReadModel>(dayCount * orderedHosters.Length);

        for (var day = startDay; day <= endDay; day = day.AddDays(1))
        {
            for (var index = 0; index < orderedHosters.Length; index++)
            {
                if (orderedHosters[index].Deltas.TryGetValue(day, out var delta))
                {
                    orderedHosters[index].RunningBytes = Math.Max(
                        0L,
                        orderedHosters[index].RunningBytes + delta
                    );
                }

                series.Add(
                    new OnlineVolumeByHosterDayReadModel(
                        day,
                        orderedHosters[index].HosterName,
                        orderedHosters[index].RunningBytes
                    )
                );
            }
        }

        return series;
    }

    public async Task<IReadOnlyList<UploadOutcomeDayReadModel>> GetUploadOutcomesPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    )
    {
        var uploadsQuery = dbRead
            .Uploads.Where(upload =>
                upload.UploadState == UploadState.Completed
                || upload.UploadState == UploadState.Failed
                || upload.UploadState == UploadState.Canceled
            )
            .Select(upload => new
            {
                OccurredAt = upload.UploadedAt ?? upload.CreatedAt,
                upload.UploadState,
            });

        if (from is not null)
        {
            var fromDateTime = from.Value.ToDateTime(TimeOnly.MinValue);
            uploadsQuery = uploadsQuery.Where(upload => upload.OccurredAt >= fromDateTime);
        }

        if (to is not null)
        {
            var toExclusive = to.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
            uploadsQuery = uploadsQuery.Where(upload => upload.OccurredAt < toExclusive);
        }

        var outcomes = await uploadsQuery
            .GroupBy(upload => new { Day = upload.OccurredAt.Date, upload.UploadState })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.UploadState,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        return outcomes
            .GroupBy(entry => DateOnly.FromDateTime(entry.Day))
            .OrderBy(group => group.Key)
            .Select(group => new UploadOutcomeDayReadModel(
                group.Key,
                group.Where(e => e.UploadState == UploadState.Completed).Sum(e => e.Count),
                group.Where(e => e.UploadState == UploadState.Failed).Sum(e => e.Count),
                group.Where(e => e.UploadState == UploadState.Canceled).Sum(e => e.Count)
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

        var completedCounts = await dbRead
            .Uploads.Where(upload =>
                upload.HosterRegistrationId != null && upload.UploadState == UploadState.Completed
            )
            .GroupBy(upload => new
            {
                HosterRegistrationId = upload.HosterRegistrationId!.Value,
                upload.OnlineState,
            })
            .Select(group => new
            {
                group.Key.HosterRegistrationId,
                group.Key.OnlineState,
                Count = group.Count(),
            })
            .ToListAsync(cancellationToken);

        var failedCounts = await dbRead
            .Uploads.Where(upload =>
                upload.HosterRegistrationId != null && upload.UploadState == UploadState.Failed
            )
            .GroupBy(upload => upload.HosterRegistrationId!.Value)
            .Select(group => new { HosterRegistrationId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(
                entry => entry.HosterRegistrationId,
                entry => entry.Count,
                cancellationToken
            );

        var completedCountsByHoster = completedCounts
            .GroupBy(entry => entry.HosterRegistrationId)
            .ToDictionary(
                group => group.Key,
                group => group.ToDictionary(entry => entry.OnlineState, entry => entry.Count)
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
                    failedCounts.GetValueOrDefault(hoster.Id)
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
            archive =>
                archive.ArchiveState == ArchiveState.CreationFailed
                || archive.ArchiveState == ArchiveState.MissingFiles,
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
