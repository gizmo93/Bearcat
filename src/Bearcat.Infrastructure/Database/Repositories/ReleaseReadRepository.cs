using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Bearcat.Abstractions.Archiver;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.ImageHoster.Results;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Abstractions.Media;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.Shared.ForumPostRendering;
using Bearcat.Domain.Shared.PostQueue;
using Bearcat.Domain.UseCases.ManageAdditionalArchiveContents.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.UseCases.ManageUploads.ReadModels;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ReleaseReadRepository(
    IBearcatReadDbContext dbRead,
    IArchiverFactory archiverFactory,
    ILinkCrypterFactory linkCrypterFactory,
    IHosterFactory hosterFactory
) : IReleaseReadRepository, IReleaseForumPostUploadRepository, IForumPostImageLinkRepository
{
    internal static readonly Expression<
        Func<Release, bool>
    > AllUploadsLinkCrypterContainersAndImagesAreComplete = r =>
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
                    .All(lc => lc.LinkCrypterContainers.Any())
                && uc.LinkCrypters.Where(lc =>
                        lc.ContainerScope == LinkCrypterContainerScope.ReleaseAllHosters
                        && lc.LinkCrypterRegistration.IsActive
                    )
                    .All(lc =>
                        r.LinkCrypterContainers.Any(c =>
                            c.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                            && c.LinkCrypterRegistrationId == lc.LinkCrypterRegistrationId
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
        Func<Release, bool>
    > HasCompletedUploadNewerThanUploadsPostedAt = r =>
        r.UploadConfigs.AsQueryable()
            .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
            .Any(uc =>
                uc.CollectionUploadSlotId == null
                && uc.Uploads.Any(u =>
                    u.UploadState == UploadState.Completed
                    && u.UploadedAt != null
                    && (r.UploadsPostedAt == null || u.UploadedAt > r.UploadsPostedAt)
                )
            );

    internal static readonly Expression<Func<Release, bool>> IsReadyForPostQueue =
        Expression.Lambda<Func<Release, bool>>(
            Expression.AndAlso(
                HasCompletedUploadNewerThanUploadsPostedAt.Body,
                Expression.Invoke(
                    AllUploadsLinkCrypterContainersAndImagesAreComplete,
                    HasCompletedUploadNewerThanUploadsPostedAt.Parameters
                )
            ),
            HasCompletedUploadNewerThanUploadsPostedAt.Parameters
        );

    private static readonly Expression<Func<Release, bool>> IsNotReadyForPostQueue =
        Expression.Lambda<Func<Release, bool>>(
            Expression.Not(IsReadyForPostQueue.Body),
            IsReadyForPostQueue.Parameters
        );

    public async Task<PagedResult<ReleaseReadModel>> SearchReleasesAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);

        var releasesQuery = await ApplyReleaseSearchAsync(query, cancellationToken);
        var totalCount = await releasesQuery.CountAsync(cancellationToken);

        var releases = await ApplyReleaseSortOrder(releasesQuery, query.SortOrder)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(ToReleaseReadModel())
            .ToListAsync(cancellationToken: cancellationToken);

        return new PagedResult<ReleaseReadModel>(releases, totalCount, pageIndex, pageSize);
    }

    public async Task<PagedResult<ReleaseSearchResultReadModel>> SearchReleaseResultsAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);

        var releasesQuery = await ApplyReleaseSearchAsync(query, cancellationToken);
        var totalCount = await releasesQuery.CountAsync(cancellationToken);

        var releaseRows = await ApplyReleaseSortOrder(releasesQuery, query.SortOrder)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                ReleaseId = r.Id,
                r.Name,
                r.ReleaseType,
                r.ReleaseContentType,
                r.PrimaryLanguageCode,
                r.ReleaseGroupId,
                ReleaseGroupName = r.ReleaseGroup.Name,
                r.ReleaseFolderPath,
                r.CreatedAt,
                r.UploadsPostedAt,
                MetadataTitle = r.Metadata == null ? null : r.Metadata.Title,
                CoverUrl = r.Metadata == null ? null : r.Metadata.CoverUrl,
                Year = r.Classification == null ? null : r.Classification.Year,
                Resolution = r.Classification == null
                || r.Classification.Resolution == ReleaseResolution.Unknown
                    ? null
                    : (ReleaseResolution?)r.Classification.Resolution,
                Source = r.Classification == null
                || r.Classification.Source == ReleaseSource.Unknown
                    ? null
                    : (ReleaseSource?)r.Classification.Source,
                UploadConfigs = r
                    .UploadConfigs.Select(uc => new
                    {
                        uc.Id,
                        UploadTargetName = uc.HosterRegistrationId != null
                            ? uc.HosterRegistration!.Name
                            : uc.HosterAccountPool!.Name,
                        OnlineState = uc.Uploads.Any(u => u.OnlineState == OnlineState.Online)
                            ? OnlineState.Online
                        : uc.Uploads.Any(u => u.OnlineState == OnlineState.PartiallyOnline)
                            ? OnlineState.PartiallyOnline
                        : OnlineState.Offline,
                    })
                    .OrderBy(uc => uc.UploadTargetName)
                    .ThenBy(uc => uc.Id)
                    .Select(uc => new ReleaseSearchResultUploadConfigReadModel(
                        uc.Id,
                        uc.UploadTargetName,
                        uc.OnlineState
                    ))
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var pageReleaseIds = releaseRows.Select(row => row.ReleaseId).ToList();

        var readyForPostQueueReleaseIds = await dbRead
            .Releases.Where(r => pageReleaseIds.Contains(r.Id))
            .Where(IsReadyForPostQueue)
            .Select(r => r.Id)
            .ToHashSetAsync(cancellationToken);

        var releases = releaseRows
            .Select(row => new ReleaseSearchResultReadModel(
                ReleaseId: row.ReleaseId,
                Name: row.Name,
                ReleaseType: row.ReleaseType,
                ReleaseContentType: row.ReleaseContentType,
                PrimaryLanguageCode: row.PrimaryLanguageCode,
                ReleaseGroupId: row.ReleaseGroupId,
                ReleaseGroupName: row.ReleaseGroupName,
                ReleaseFolderPath: row.ReleaseFolderPath,
                CreatedAt: row.CreatedAt == DateTime.MinValue ? null : row.CreatedAt,
                UploadsPostedAt: row.UploadsPostedAt,
                MetadataTitle: row.MetadataTitle,
                CoverUrl: row.CoverUrl,
                Year: row.Year,
                Resolution: row.Resolution,
                Source: row.Source,
                UploadConfigs: row.UploadConfigs,
                IsReadyForPostQueue: readyForPostQueueReleaseIds.Contains(row.ReleaseId)
            ))
            .ToList();

        return new PagedResult<ReleaseSearchResultReadModel>(
            Items: releases,
            TotalCount: totalCount,
            PageIndex: pageIndex,
            PageSize: pageSize
        );
    }

    public async Task<ReleaseOnlineStateCounts> CountReleasesByOnlineStateAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var releasesQuery = await ApplyReleaseSearchAsync(
            query with
            {
                OnlineState = null,
            },
            cancellationToken
        );

        var countsByOnlineState = await releasesQuery
            .GroupBy(r => r.OnlineState)
            .Select(group => new { OnlineState = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.OnlineState, group => group.Count, cancellationToken);

        return new ReleaseOnlineStateCounts(
            TotalCount: countsByOnlineState.Values.Sum(),
            OnlineCount: countsByOnlineState.GetValueOrDefault(OnlineState.Online),
            PartiallyOnlineCount: countsByOnlineState.GetValueOrDefault(
                OnlineState.PartiallyOnline
            ),
            OfflineCount: countsByOnlineState.GetValueOrDefault(OnlineState.Offline),
            WithoutUploadConfigsCount: countsByOnlineState.GetValueOrDefault(OnlineState.Unknown)
        );
    }

    public async Task<IReadOnlyList<int>> GetReleaseIdsOfSearchAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var releasesQuery = await ApplyReleaseSearchAsync(query, cancellationToken);
        return await releasesQuery.Select(r => r.Id).ToListAsync(cancellationToken);
    }

    public IReadOnlyList<ArchiverDto> GetArchiverFilterOptions()
    {
        return archiverFactory
            .GetArchivers()
            .OrderBy(a => a.Name)
            .ThenBy(a => a.FileExtension)
            .ToList();
    }

    public async Task<ReleaseReadModel?> GetReleaseAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var releasesById = await GetReleasesByIdAsync([releaseId], cancellationToken);
        return releasesById.GetValueOrDefault(releaseId);
    }

    public async Task<IReadOnlyDictionary<int, ReleaseReadModel>> GetReleasesByIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(r => EF.Parameter(releaseIds).Contains(r.Id))
            .Select(ToReleaseReadModel())
            .ToDictionaryAsync(release => release.ReleaseId, cancellationToken);
    }

    public async Task<
        IReadOnlyList<UnmanagedArchiveFolderReadModel>
    > GetUnmanagedArchiveFoldersAsync(int releaseId, CancellationToken cancellationToken = default)
    {
        var archiveFolders = await dbRead
            .Releases.Where(release => release.Id == releaseId)
            .SelectMany(release => release.ArchiveConfigs)
            .SelectMany(config => config.Archives)
            .Where(archive => archive.ArchiveState == ArchiveState.Created)
            .Select(archive => new
            {
                archive.ArchiveFolderPath,
                ArchiveStorageFolderName = archive.ArchiveStorageFolder != null
                    ? archive.ArchiveStorageFolder.Name
                    : null,
                HasLocalWorkingCopyFiles = archive.ArchiveStorageFolderId != null
                    && archive.ArchiveFiles.Any(file =>
                        file.FullFileName.Substring(0, archive.ArchiveFolderPath.Length + 1)
                        != archive.ArchiveFolderPath + QueryPathSeparator.DirectorySeparator
                    ),
            })
            .Distinct()
            .OrderBy(folder => folder.ArchiveFolderPath)
            .ToListAsync(cancellationToken);

        return archiveFolders
            .Select(folder => new UnmanagedArchiveFolderReadModel(
                folder.ArchiveFolderPath,
                folder.ArchiveStorageFolderName,
                folder.HasLocalWorkingCopyFiles
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<ReleaseOverviewUploadReadModel>> GetReleaseOverviewAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var uploadConfigs = await dbRead
            .UploadConfigs.Where(c => c.ReleaseId == releaseId)
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                UploadConfigId = c.Id,
                UploadConfigName = c.Name,
                UploadTargetName = c.HosterRegistrationId != null
                    ? c.HosterRegistration!.Name
                    : c.HosterAccountPool!.Name,
                c.UploadSource,
            })
            .ToListAsync(cancellationToken: cancellationToken);

        var latestUploads = await dbRead
            .Uploads.Where(u => u.UploadConfig.ReleaseId == releaseId)
            .GroupBy(u => u.UploadConfigId)
            .Select(g =>
                g.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                    .ThenByDescending(u => u.Id)
                    .Select(u => new
                    {
                        u.UploadConfigId,
                        UploadId = u.Id,
                        u.CreatedAt,
                        u.UploadedAt,
                        u.UploadState,
                        u.OnlineState,
                        u.NotFullyOnlineSince,
                        LinkCount = u.UploadedFiles.Count,
                        ErrorMessages = u.ErrorMessages,
                        ArchivePassword = u.Archive == null
                            ? null
                            : u.Archive.ArchiveConfig.ArchivePassword,
                    })
                    .First()
            )
            .ToListAsync(cancellationToken: cancellationToken);

        var uploadIds = latestUploads.Select(u => u.UploadId).ToList();
        var linksByUploadId = new Dictionary<int, List<ReleaseOverviewLinkCrypterLinkReadModel>>();

        if (uploadIds.Count > 0)
        {
            var releaseContainerLinks = await dbRead
                .LinkCrypterContainers.Where(c =>
                    c.Scope == LinkCrypterContainerScope.Release
                    && c.UploadId != null
                    && uploadIds.Contains(c.UploadId.Value)
                    && c.Upload!.UploadConfig.ReleaseId == releaseId
                )
                .Select(c => new
                {
                    UploadId = c.UploadId!.Value,
                    LinkCrypterContainerId = c.Id,
                    LinkCrypterRegistrationName = c.LinkCrypterRegistration.Name,
                    LinkCrypterClassName = c.LinkCrypterRegistration.LinkCrypterClassName,
                    c.ContainerUrl,
                    c.Scope,
                    c.State,
                    c.CreatedAt,
                    Errors = c.Errors,
                })
                .ToListAsync(cancellationToken: cancellationToken);

            var collectionContainerLinks = await dbRead
                .LinkCrypterContainerSourceUploads.Where(source =>
                    uploadIds.Contains(source.UploadId)
                    && source.Upload.UploadConfig.ReleaseId == releaseId
                    && (
                        source.LinkCrypterContainer.Scope
                            == LinkCrypterContainerScope.ReleaseCollection
                        || source.LinkCrypterContainer.Scope
                            == LinkCrypterContainerScope.ReleaseAllHosters
                    )
                )
                .Select(source => new
                {
                    source.UploadId,
                    LinkCrypterContainerId = source.LinkCrypterContainer.Id,
                    LinkCrypterRegistrationName = source
                        .LinkCrypterContainer
                        .LinkCrypterRegistration
                        .Name,
                    LinkCrypterClassName = source
                        .LinkCrypterContainer
                        .LinkCrypterRegistration
                        .LinkCrypterClassName,
                    source.LinkCrypterContainer.ContainerUrl,
                    source.LinkCrypterContainer.Scope,
                    source.LinkCrypterContainer.State,
                    source.LinkCrypterContainer.CreatedAt,
                    Errors = source.LinkCrypterContainer.Errors,
                })
                .ToListAsync(cancellationToken: cancellationToken);

            linksByUploadId = releaseContainerLinks
                .Concat(collectionContainerLinks)
                .OrderBy(link => link.LinkCrypterRegistrationName)
                .ThenBy(link => link.LinkCrypterContainerId)
                .GroupBy(link => link.UploadId)
                .ToDictionary(
                    group => group.Key,
                    group =>
                        group
                            .Select(link => new ReleaseOverviewLinkCrypterLinkReadModel(
                                LinkCrypterContainerId: link.LinkCrypterContainerId,
                                LinkCrypterRegistrationName: link.LinkCrypterRegistrationName,
                                LinkCrypterClassName: link.LinkCrypterClassName,
                                ContainerUrl: link.ContainerUrl,
                                Scope: link.Scope,
                                State: link.State,
                                CreatedAt: link.CreatedAt,
                                Errors: link.Errors
                            ))
                            .ToList()
                );
        }

        var latestUploadByConfigId = latestUploads.ToDictionary(u => u.UploadConfigId);

        var latestUploadIds = latestUploads.Select(u => u.UploadId).ToList();
        var fileErrorsByUploadId = await GetFileErrorSummariesAsync(
            latestUploadIds,
            cancellationToken
        );
        var reuploadableUploadIds = await GetReuploadableUploadIdsAsync(
            latestUploadIds,
            cancellationToken
        );

        return uploadConfigs
            .Select(config =>
            {
                latestUploadByConfigId.TryGetValue(config.UploadConfigId, out var upload);

                IReadOnlyList<ReleaseOverviewLinkCrypterLinkReadModel> links =
                    upload is not null
                    && linksByUploadId.TryGetValue(upload.UploadId, out var uploadLinks)
                        ? uploadLinks
                        : [];

                var fileErrors = upload is null
                    ? UploadFileErrorSummary.Empty
                    : fileErrorsByUploadId.GetValueOrDefault(
                        upload.UploadId,
                        UploadFileErrorSummary.Empty
                    );

                return new ReleaseOverviewUploadReadModel(
                    config.UploadConfigId,
                    config.UploadConfigName,
                    config.UploadTargetName,
                    config.UploadSource,
                    upload?.UploadId,
                    upload?.CreatedAt,
                    upload?.UploadedAt,
                    upload?.UploadState,
                    upload?.OnlineState,
                    upload?.NotFullyOnlineSince,
                    upload?.LinkCount ?? 0,
                    upload?.ErrorMessages ?? [],
                    upload?.ArchivePassword,
                    links,
                    fileErrors,
                    upload is not null && reuploadableUploadIds.Contains(upload.UploadId)
                );
            })
            .ToList();
    }

    public async Task<IReadOnlyList<ReleasePostQueueItemReadModel>> GetPostQueueAsync(
        CancellationToken cancellationToken = default
    )
    {
        var openReleases = await dbRead
            .Releases.Where(IsReadyForPostQueue)
            .Select(r => new
            {
                r.Id,
                r.Name,
                LatestUploadedAt = r
                    .UploadConfigs.Where(uc => uc.CollectionUploadSlotId == null)
                    .SelectMany(uc => uc.Uploads)
                    .Where(u => u.UploadState == UploadState.Completed && u.UploadedAt != null)
                    .Max(u => u.UploadedAt),
            })
            .ToListAsync(cancellationToken);

        if (openReleases.Count == 0)
        {
            return [];
        }

        var openReleaseIds = openReleases.Select(r => r.Id).ToList();

        var latestUploads = await dbRead
            .Uploads.Where(u =>
                u.UploadConfig.CollectionUploadSlotId == null
                && EF.Parameter(openReleaseIds).Contains(u.UploadConfig.ReleaseId)
            )
            .GroupBy(u => u.UploadConfigId)
            .Select(g =>
                g.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                    .ThenByDescending(u => u.Id)
                    .Select(u => new
                    {
                        u.UploadConfig.ReleaseId,
                        GroupName = u.UploadConfig.ArchiveConfig != null
                            ? u.UploadConfig.ArchiveConfig.Name
                            : u.UploadConfig.Name,
                        IsVideoUploadGroup = u.UploadConfig.UploadSource == UploadSource.VideoFiles,
                        HosterAccountOrPoolName = u.HosterRegistrationId != null
                            ? u.HosterRegistration!.Name
                            : u.UploadConfig.HosterAccountPool!.Name,
                        UploadId = u.Id,
                        LinkCount = u.UploadedFiles.Count,
                    })
                    .First()
            )
            .ToListAsync(cancellationToken);

        var uploadIds = latestUploads.Select(u => u.UploadId).ToList();

        var containerRows = await dbRead
            .LinkCrypterContainers.Where(c =>
                (
                    c.Scope == LinkCrypterContainerScope.Release
                    && c.UploadId != null
                    && EF.Parameter(uploadIds).Contains(c.UploadId.Value)
                )
                || (
                    c.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                    && c.ReleaseId != null
                    && EF.Parameter(openReleaseIds).Contains(c.ReleaseId.Value)
                )
            )
            .Select(c => new
            {
                ReleaseId = c.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                    ? c.ReleaseId!.Value
                    : c.Upload!.UploadConfig.ReleaseId,
                LinkCrypterRegistrationName = c.LinkCrypterRegistration.Name,
            })
            .ToListAsync(cancellationToken);

        var uploadGroupsByReleaseId = latestUploads
            .GroupBy(u => u.ReleaseId)
            .ToDictionary(
                releaseGroup => releaseGroup.Key,
                releaseGroup =>
                    releaseGroup
                        .GroupBy(u => new { u.GroupName, u.IsVideoUploadGroup })
                        .OrderBy(uploadGroup => uploadGroup.Key.GroupName)
                        .ThenBy(uploadGroup => uploadGroup.Key.IsVideoUploadGroup)
                        .Select(uploadGroup => new ReleasePostQueueUploadGroupReadModel(
                            GroupName: uploadGroup.Key.GroupName,
                            IsVideoUploadGroup: uploadGroup.Key.IsVideoUploadGroup,
                            Hosters: uploadGroup
                                .GroupBy(u => u.HosterAccountOrPoolName)
                                .OrderBy(hosterGroup => hosterGroup.Key)
                                .Select(hosterGroup => new PostQueueHosterReadModel(
                                    HosterAccountOrPoolName: hosterGroup.Key,
                                    LinkCount: hosterGroup.Sum(u => u.LinkCount)
                                ))
                                .ToList()
                        ))
                        .ToList()
            );

        var containersByReleaseId = containerRows
            .GroupBy(c => c.ReleaseId)
            .ToDictionary(
                releaseGroup => releaseGroup.Key,
                releaseGroup =>
                    releaseGroup
                        .GroupBy(c => c.LinkCrypterRegistrationName)
                        .OrderBy(registrationGroup => registrationGroup.Key)
                        .Select(registrationGroup => new PostQueueContainerReadModel(
                            LinkCrypterRegistrationName: registrationGroup.Key,
                            Count: registrationGroup.Count()
                        ))
                        .ToList()
            );

        return openReleases
            .OrderByDescending(r => r.LatestUploadedAt)
            .ThenBy(r => r.Name)
            .Select(r => new ReleasePostQueueItemReadModel(
                ReleaseId: r.Id,
                ReleaseName: r.Name,
                LatestUploadedAt: r.LatestUploadedAt!.Value,
                UploadGroups: uploadGroupsByReleaseId.GetValueOrDefault(r.Id, []),
                Containers: containersByReleaseId.GetValueOrDefault(r.Id, [])
            ))
            .ToList();
    }

    public async Task<int> CountPostQueueAsync(CancellationToken cancellationToken = default)
    {
        return await dbRead.Releases.CountAsync(IsReadyForPostQueue, cancellationToken);
    }

    public async Task<
        PagedResult<ReleaseQualityIssueQueueItemReadModel>
    > GetQualityIssuesQueueAsync(
        ReleaseQualityIssueQueueSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);
        var failedReleasesQuery = dbRead.Releases.Where(r =>
            r.QualityGateState == QualityGateState.Failed
        );

        var totalCount = await failedReleasesQuery.CountAsync(cancellationToken);

        var items = await failedReleasesQuery
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(r => new ReleaseQualityIssueQueueItemReadModel(
                r.Id,
                r.Name,
                r.ReleaseGroup.Name,
                r.QualityGateEvaluatedAt,
                r.QualityIssues.Select(issue => issue.Description).ToList()
            ))
            .ToListAsync(cancellationToken);

        return new PagedResult<ReleaseQualityIssueQueueItemReadModel>(
            items,
            totalCount,
            pageIndex,
            pageSize
        );
    }

    public async Task<int> CountQualityIssuesQueueAsync(
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead.Releases.CountAsync(
            r => r.QualityGateState == QualityGateState.Failed,
            cancellationToken
        );
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ReleaseForumPostUploadReadModel>>
    > GetForumPostUploadsByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var uploadConfigs = await dbRead
            .UploadConfigs.Where(c => EF.Parameter(releaseIds).Contains(c.ReleaseId))
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                c.ReleaseId,
                UploadConfigId = c.Id,
                UploadConfigName = c.Name,
                c.CollectionUploadSlotId,
                c.UploadSource,
                HosterRegistrationHosterClassName = c.HosterRegistrationId != null
                    ? c.HosterRegistration!.HosterClassName
                    : null,
                HosterAccountPoolHosterClassName = c.HosterAccountPoolId != null
                    ? c.HosterAccountPool!.HosterClassName
                    : null,
                ArchiverName = c.ArchiveConfig != null ? c.ArchiveConfig.ArchiverName : null,
                ArchivePassword = c.ArchiveConfig != null ? c.ArchiveConfig.ArchivePassword : null,
                LinkCrypters = c
                    .LinkCrypters.Select(linkCrypter => new
                    {
                        linkCrypter.LinkCrypterRegistrationId,
                        linkCrypter.ContainerScope,
                        Name = linkCrypter.LinkCrypterRegistration.Name,
                        linkCrypter.LinkCrypterRegistration.LinkCrypterClassName,
                        linkCrypter.Password,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken: cancellationToken);

        var latestUploads = await dbRead
            .Uploads.Where(u => EF.Parameter(releaseIds).Contains(u.UploadConfig.ReleaseId))
            .GroupBy(u => u.UploadConfigId)
            .Select(g =>
                g.OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
                    .ThenByDescending(u => u.Id)
                    .Select(u => new
                    {
                        u.UploadConfigId,
                        UploadId = u.Id,
                        u.UploadedAt,
                        HosterRegistrationName = u.HosterRegistrationId != null
                            ? u.HosterRegistration!.Name
                            : null,
                        HosterRegistrationHosterClassName = u.HosterRegistrationId != null
                            ? u.HosterRegistration!.HosterClassName
                            : null,
                    })
                    .First()
            )
            .ToListAsync(cancellationToken: cancellationToken);

        var latestUploadByConfigId = latestUploads.ToDictionary(u => u.UploadConfigId);
        var uploadIds = latestUploads.Select(u => u.UploadId).ToList();

        var linksByUploadId = new Dictionary<int, IReadOnlyList<string>>();
        var embedLinksByUploadId = new Dictionary<int, IReadOnlyList<string>>();
        var fileSizesByUploadId = new Dictionary<int, IReadOnlyList<long?>>();
        var containers =
            new List<(
                int UploadId,
                int LinkCrypterRegistrationId,
                LinkCrypterContainerScope Scope,
                string ContainerUrl,
                string? StatusImageId,
                DateTime CreatedAt
            )>();

        if (uploadIds.Count > 0)
        {
            var directLinks = await dbRead
                .UploadedFiles.Where(f => EF.Parameter(uploadIds).Contains(f.UploadId))
                .OrderBy(f =>
                    f.ArchiveFile != null ? f.ArchiveFile.FullFileName : f.VideoFileRelativePath
                )
                .ThenBy(f => f.Id)
                .Select(f => new
                {
                    f.UploadId,
                    f.HosterFileLink,
                    f.HosterEmbedLink,
                    f.SizeBytes,
                })
                .ToListAsync(cancellationToken: cancellationToken);

            linksByUploadId = directLinks
                .GroupBy(link => link.UploadId)
                .ToDictionary(
                    group => group.Key,
                    group =>
                        (IReadOnlyList<string>)group.Select(link => link.HosterFileLink).ToList()
                );
            embedLinksByUploadId = directLinks
                .Where(link => link.HosterEmbedLink is not null)
                .GroupBy(link => link.UploadId)
                .ToDictionary(
                    group => group.Key,
                    group =>
                        (IReadOnlyList<string>)group.Select(link => link.HosterEmbedLink!).ToList()
                );

            fileSizesByUploadId = directLinks
                .GroupBy(link => link.UploadId)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<long?>)group.Select(link => link.SizeBytes).ToList()
                );

            var releaseContainers = await dbRead
                .LinkCrypterContainers.Where(c =>
                    c.Scope == LinkCrypterContainerScope.Release
                    && c.UploadId != null
                    && EF.Parameter(uploadIds).Contains(c.UploadId.Value)
                )
                .Select(c => new
                {
                    UploadId = c.UploadId!.Value,
                    c.LinkCrypterRegistrationId,
                    c.Scope,
                    c.ContainerUrl,
                    c.StatusImageId,
                    c.CreatedAt,
                })
                .ToListAsync(cancellationToken: cancellationToken);

            var collectionContainers = await dbRead
                .LinkCrypterContainerSourceUploads.Where(source =>
                    EF.Parameter(uploadIds).Contains(source.UploadId)
                    && (
                        source.LinkCrypterContainer.Scope
                            == LinkCrypterContainerScope.ReleaseCollection
                        || source.LinkCrypterContainer.Scope
                            == LinkCrypterContainerScope.ReleaseAllHosters
                    )
                )
                .Select(source => new
                {
                    source.UploadId,
                    source.LinkCrypterContainer.LinkCrypterRegistrationId,
                    source.LinkCrypterContainer.Scope,
                    source.LinkCrypterContainer.ContainerUrl,
                    source.LinkCrypterContainer.StatusImageId,
                    source.LinkCrypterContainer.CreatedAt,
                })
                .ToListAsync(cancellationToken: cancellationToken);

            containers.AddRange(
                releaseContainers.Select(c =>
                    (
                        c.UploadId,
                        c.LinkCrypterRegistrationId,
                        c.Scope,
                        c.ContainerUrl,
                        c.StatusImageId,
                        c.CreatedAt
                    )
                )
            );
            containers.AddRange(
                collectionContainers.Select(c =>
                    (
                        c.UploadId,
                        c.LinkCrypterRegistrationId,
                        c.Scope,
                        c.ContainerUrl,
                        c.StatusImageId,
                        c.CreatedAt
                    )
                )
            );
        }

        var containersByUploadId = containers.ToLookup(c => c.UploadId);

        var archiverNamesByClassName = archiverFactory
            .GetArchivers()
            .ToDictionary(archiver => archiver.ClassName, archiver => archiver.Name);

        var uploads = uploadConfigs
            .Select(config =>
            {
                latestUploadByConfigId.TryGetValue(config.UploadConfigId, out var upload);

                IReadOnlyList<string> links =
                    upload is not null && linksByUploadId.TryGetValue(upload.UploadId, out var l)
                        ? l
                        : [];
                IReadOnlyList<string> embedLinks =
                    upload is not null
                    && embedLinksByUploadId.TryGetValue(upload.UploadId, out var uploadEmbedLinks)
                        ? uploadEmbedLinks
                        : [];

                IReadOnlyList<long?> fileSizes =
                    upload is not null
                    && fileSizesByUploadId.TryGetValue(upload.UploadId, out var uploadFileSizes)
                        ? uploadFileSizes
                        : [];

                var linkCrypters = config
                    .LinkCrypters.Select(linkCrypter =>
                    {
                        var isAllHostersLinkCrypter =
                            linkCrypter.ContainerScope
                            == LinkCrypterContainerScope.ReleaseAllHosters;
                        var container = upload is null
                            ? default
                            : containersByUploadId[upload.UploadId]
                                .FirstOrDefault(c =>
                                    c.LinkCrypterRegistrationId
                                        == linkCrypter.LinkCrypterRegistrationId
                                    && (c.Scope == LinkCrypterContainerScope.ReleaseAllHosters)
                                        == isAllHostersLinkCrypter
                                );

                        return new ReleaseForumPostLinkCrypterReadModel(
                            LinkCrypterClassName: linkCrypter.LinkCrypterClassName,
                            Name: linkCrypter.Name,
                            Password: linkCrypter.Password,
                            ContainerUrl: container.ContainerUrl ?? string.Empty,
                            StatusImageId: container.StatusImageId,
                            CreatedAt: container.CreatedAt
                        );
                    })
                    .ToList();

                var hosterClassName = upload?.HosterRegistrationHosterClassName
                    ?? config.HosterRegistrationHosterClassName
                    ?? config.HosterAccountPoolHosterClassName!;

                return (
                    config.ReleaseId,
                    Upload: new ReleaseForumPostUploadReadModel(
                        UploadConfigName: config.UploadConfigName,
                        CollectionUploadSlotId: config.CollectionUploadSlotId,
                        HosterClassName: hosterClassName,
                        HosterName: hosterFactory.GetByName(hosterClassName).Name,
                        HosterRegistrationName: upload?.HosterRegistrationName ?? string.Empty,
                        IsVideoUpload: config.UploadSource == UploadSource.VideoFiles,
                        ArchiveFormat: config.ArchiverName is null
                            ? null
                            : archiverNamesByClassName.GetValueOrDefault(
                                config.ArchiverName,
                                config.ArchiverName
                            ),
                        ArchivePassword: config.ArchivePassword,
                        UploadedAt: upload?.UploadedAt,
                        Links: links,
                        EmbedLinks: embedLinks,
                        FileSizesBytes: fileSizes,
                        LinkCrypters: linkCrypters
                    )
                );
            })
            .ToList();

        return uploads
            .GroupBy(row => row.ReleaseId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<ReleaseForumPostUploadReadModel>)
                        group.Select(row => row.Upload).ToList()
            );
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ReleaseForumPostLinkCrypterReadModel>>
    > GetForumPostAllHostersLinkCryptersByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var linkCrypters = await dbRead
            .LinkCrypterContainers.Where(c =>
                c.Scope == LinkCrypterContainerScope.ReleaseAllHosters
                && c.ReleaseId != null
                && EF.Parameter(releaseIds).Contains(c.ReleaseId.Value)
                && c.ContainerUrl != string.Empty
            )
            .OrderBy(c => c.LinkCrypterRegistration.Name)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                ReleaseId = c.ReleaseId!.Value,
                LinkCrypter = new ReleaseForumPostLinkCrypterReadModel(
                    LinkCrypterClassName: c.LinkCrypterRegistration.LinkCrypterClassName,
                    Name: c.LinkCrypterRegistration.Name,
                    Password: c.Password,
                    ContainerUrl: c.ContainerUrl,
                    StatusImageId: c.StatusImageId,
                    CreatedAt: c.CreatedAt
                ),
            })
            .ToListAsync(cancellationToken);

        return linkCrypters
            .GroupBy(row => row.ReleaseId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<ReleaseForumPostLinkCrypterReadModel>)
                        group.Select(row => row.LinkCrypter).ToList()
            );
    }

    public async Task<
        IReadOnlyList<ReleaseOverviewImageUploadReadModel>
    > GetReleaseOverviewImageUploadsAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var imageUploadConfigs = await dbRead
            .ImageUploadConfigs.Where(c =>
                c.ReleaseId == releaseId
                && (c.UploadCover || c.UploadScreenshots || c.UploadScreenshotGrid)
            )
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                ImageUploadConfigId = c.Id,
                ImageUploadConfigName = c.Name,
                c.ImageHosterRegistration.Name,
                c.UploadCover,
                c.UploadScreenshots,
                c.UploadScreenshotGrid,
                LatestImageUpload = c
                    .ImageUploads.Where(upload => upload.ReleaseScreenshotId == null)
                    .OrderByDescending(upload => upload.UploadedAt ?? upload.CreatedAt)
                    .ThenByDescending(upload => upload.Id)
                    .Select(upload => new
                    {
                        ImageUploadId = upload.Id,
                        upload.CreatedAt,
                        upload.UploadedAt,
                        upload.UploadState,
                        ErrorMessages = upload.ErrorMessages,
                        ImageUrls = upload
                            .ImageUrls.OrderBy(url => url.ImageSize)
                            .ThenBy(url => url.Id)
                            .Select(url => new { url.ImageSize, url.Url })
                            .ToList(),
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var screenshots = await dbRead
            .ReleaseScreenshots.Where(screenshot => screenshot.ReleaseId == releaseId)
            .OrderBy(screenshot => screenshot.Kind)
            .ThenBy(screenshot => screenshot.Index)
            .Select(screenshot => new
            {
                screenshot.Id,
                screenshot.Kind,
                screenshot.Index,
                screenshot.Timestamp,
            })
            .ToListAsync(cancellationToken);

        var screenshotImageUploads = await dbRead
            .ImageUploads.Where(upload =>
                upload.ImageUploadConfig.ReleaseId == releaseId
                && upload.ReleaseScreenshotId != null
            )
            .Select(upload => new
            {
                upload.Id,
                upload.ImageUploadConfigId,
                ReleaseScreenshotId = upload.ReleaseScreenshotId!.Value,
                upload.CreatedAt,
                upload.UploadedAt,
                upload.UploadState,
                upload.ErrorMessages,
            })
            .ToListAsync(cancellationToken);

        var screenshotImageUploadUrls = await dbRead
            .ImageUploadUrls.Where(url =>
                url.ImageUpload.ImageUploadConfig.ReleaseId == releaseId
                && url.ImageUpload.ReleaseScreenshotId != null
            )
            .Select(url => new
            {
                url.ImageUploadId,
                url.ImageSize,
                url.Url,
            })
            .ToListAsync(cancellationToken);

        var urlsBySizeByImageUploadId = screenshotImageUploadUrls
            .GroupBy(url => url.ImageUploadId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyDictionary<ImageSize, string>)
                        group.ToDictionary(url => url.ImageSize, url => url.Url)
            );

        var latestScreenshotImageUploads = screenshotImageUploads
            .GroupBy(upload => (upload.ImageUploadConfigId, upload.ReleaseScreenshotId))
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .OrderByDescending(upload => upload.UploadedAt ?? upload.CreatedAt)
                        .ThenByDescending(upload => upload.Id)
                        .First()
            );

        return imageUploadConfigs
            .Select(config =>
            {
                var upload = config.LatestImageUpload;

                var urls = upload is not null
                    ? upload
                        .ImageUrls.Select(url => new ReleaseOverviewImageUploadUrlReadModel(
                            url.ImageSize,
                            url.Url
                        ))
                        .ToList()
                    : [];

                var configScreenshotImageUploads = screenshots
                    .Where(screenshot =>
                        (
                            screenshot.Kind is ReleaseScreenshotKind.Screenshot
                            && config.UploadScreenshots
                        )
                        || (
                            screenshot.Kind is ReleaseScreenshotKind.ScreenshotGrid
                            && config.UploadScreenshotGrid
                        )
                    )
                    .Select(screenshot =>
                    {
                        var screenshotImageUpload = latestScreenshotImageUploads.GetValueOrDefault(
                            (config.ImageUploadConfigId, screenshot.Id)
                        );

                        var urlsBySize = screenshotImageUpload
                            is { UploadState: UploadState.Completed }
                            ? urlsBySizeByImageUploadId.GetValueOrDefault(
                                screenshotImageUpload.Id,
                                new Dictionary<ImageSize, string>()
                            )
                            : new Dictionary<ImageSize, string>();

                        return new ReleaseOverviewScreenshotImageUploadReadModel(
                            Kind: screenshot.Kind,
                            Index: screenshot.Index,
                            Timestamp: screenshot.Timestamp,
                            UploadState: screenshotImageUpload?.UploadState,
                            ErrorMessages: screenshotImageUpload?.ErrorMessages ?? [],
                            PreviewUrl: HostedScreenshotUrls.SelectPreviewUrl(
                                screenshot.Kind,
                                urlsBySize
                            ),
                            FullUrl: HostedScreenshotUrls.SelectFullUrl(urlsBySize)
                        );
                    })
                    .ToList();

                return new ReleaseOverviewImageUploadReadModel(
                    ImageUploadConfigId: config.ImageUploadConfigId,
                    ImageUploadConfigName: config.ImageUploadConfigName,
                    ImageHosterRegistrationName: config.Name,
                    UploadCover: config.UploadCover,
                    ImageUploadId: upload?.ImageUploadId,
                    CreatedAt: upload?.CreatedAt,
                    UploadedAt: upload?.UploadedAt,
                    UploadState: upload?.UploadState,
                    ErrorMessages: upload?.ErrorMessages ?? [],
                    ImageUrls: urls,
                    ScreenshotImageUploads: configScreenshotImageUploads
                );
            })
            .ToList();
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ForumPostImageLinkReadModel>>
    > GetReleaseImageLinksByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var imageLinks = await GetImageLinksAsync(
            config =>
                config.ReleaseId != null
                && EF.Parameter(releaseIds).Contains(config.ReleaseId.Value),
            cancellationToken
        );

        var screenshotUrls = await dbRead
            .ImageUploadUrls.Where(url =>
                url.ImageUpload.ReleaseScreenshotId != null
                && url.ImageUpload.UploadState == UploadState.Completed
                && EF.Parameter(releaseIds).Contains(url.ImageUpload.ReleaseScreenshot!.ReleaseId)
                && url.ImageUploadId
                    == dbRead
                        .ImageUploads.Where(latestUpload =>
                            latestUpload.ImageUploadConfigId == url.ImageUpload.ImageUploadConfigId
                            && latestUpload.ReleaseScreenshotId
                                == url.ImageUpload.ReleaseScreenshotId
                            && latestUpload.UploadState == UploadState.Completed
                        )
                        .OrderByDescending(latestUpload =>
                            latestUpload.UploadedAt ?? latestUpload.CreatedAt
                        )
                        .ThenByDescending(latestUpload => latestUpload.Id)
                        .Select(latestUpload => latestUpload.Id)
                        .FirstOrDefault()
            )
            .OrderBy(url => url.ImageSize)
            .ThenBy(url => url.Id)
            .Select(url => new
            {
                url.ImageUpload.ImageUploadConfigId,
                url.ImageUpload.ReleaseScreenshot!.Kind,
                url.ImageUpload.ReleaseScreenshot.Index,
                url.ImageUpload.ReleaseScreenshot.Timestamp,
                Url = new ForumPostImageLinkUrlReadModel(url.ImageSize, url.Url),
            })
            .ToListAsync(cancellationToken);

        var screenshotsByConfigId = screenshotUrls
            .Where(url => url.Kind == ReleaseScreenshotKind.Screenshot)
            .GroupBy(url => (url.ImageUploadConfigId, url.Index))
            .OrderBy(screenshot => screenshot.Key.Index)
            .ToLookup(
                screenshot => screenshot.Key.ImageUploadConfigId,
                screenshot => new ForumPostScreenshotImageLinkReadModel(
                    Index: screenshot.Key.Index,
                    Timestamp: screenshot.First().Timestamp!.Value,
                    Urls: screenshot.Select(url => url.Url).ToList()
                )
            );

        var screenshotGridUrlsByConfigId = screenshotUrls
            .Where(url => url.Kind == ReleaseScreenshotKind.ScreenshotGrid)
            .ToLookup(url => url.ImageUploadConfigId, url => url.Url);

        return imageLinks
            .Select(row =>
                (
                    ReleaseId: row.ReleaseId!.Value,
                    ImageLink: row.ImageLink with
                    {
                        Screenshots = screenshotsByConfigId[row.ImageUploadConfigId].ToList(),
                        ScreenshotGridUrls = screenshotGridUrlsByConfigId[row.ImageUploadConfigId]
                            .ToList(),
                    }
                )
            )
            .GroupBy(row => row.ReleaseId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<ForumPostImageLinkReadModel>)
                        group.Select(row => row.ImageLink).ToList()
            );
    }

    public async Task<IReadOnlyList<ForumPostImageLinkReadModel>> GetCollectionImageLinksAsync(
        int releaseCollectionId,
        CancellationToken cancellationToken = default
    )
    {
        var imageLinks = await GetImageLinksAsync(
            config => config.ReleaseCollectionId == releaseCollectionId,
            cancellationToken
        );

        return imageLinks.Select(row => row.ImageLink).ToList();
    }

    private async Task<
        List<(int? ReleaseId, int ImageUploadConfigId, ForumPostImageLinkReadModel ImageLink)>
    > GetImageLinksAsync(
        Expression<Func<ImageUploadConfig, bool>> predicate,
        CancellationToken cancellationToken
    )
    {
        var configs = await dbRead
            .ImageUploadConfigs.Where(predicate)
            .OrderBy(config => config.Name)
            .ThenBy(config => config.Id)
            .Select(config => new
            {
                config.Id,
                config.ReleaseId,
                config.Name,
                config.ImageHosterRegistration.ImageHosterClassName,
                Urls = config
                    .ImageUploads.Where(upload =>
                        upload.Id
                        == dbRead
                            .ImageUploads.Where(latestUpload =>
                                latestUpload.ImageUploadConfigId == upload.ImageUploadConfigId
                                && latestUpload.ReleaseScreenshotId == null
                            )
                            .OrderByDescending(latestUpload =>
                                latestUpload.UploadedAt ?? latestUpload.CreatedAt
                            )
                            .ThenByDescending(latestUpload => latestUpload.Id)
                            .Select(latestUpload => latestUpload.Id)
                            .FirstOrDefault()
                    )
                    .SelectMany(upload =>
                        upload.ImageUrls.Select(url => new
                        {
                            url.Id,
                            url.ImageSize,
                            url.Url,
                        })
                    )
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        return configs
            .Select(config =>
                (
                    config.ReleaseId,
                    config.Id,
                    new ForumPostImageLinkReadModel(
                        ImageUploadConfigName: config.Name,
                        ImageHosterClassName: config.ImageHosterClassName,
                        Urls: config
                            .Urls.OrderBy(url => url.ImageSize)
                            .ThenBy(url => url.Id)
                            .Select(url => new ForumPostImageLinkUrlReadModel(
                                url.ImageSize,
                                url.Url
                            ))
                            .ToList(),
                        Screenshots: [],
                        ScreenshotGridUrls: []
                    )
                )
            )
            .ToList();
    }

    public async Task<ReleaseInfoReadModel?> GetReleaseInfoAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var releaseInfosByReleaseId = await GetReleaseInfosByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return releaseInfosByReleaseId.GetValueOrDefault(releaseId);
    }

    public async Task<
        IReadOnlyDictionary<int, ReleaseInfoReadModel>
    > GetReleaseInfosByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var releaseInfos = await dbRead
            .Releases.AsSplitQuery()
            .Where(release =>
                EF.Parameter(releaseIds).Contains(release.Id) && release.ReleaseInfo != null
            )
            .Select(release => new
            {
                ReleaseId = release.Id,
                release.ReleaseInfo!.NfoDatabaseClassName,
                release.ReleaseInfo.ReleaseName,
                release.ReleaseInfo.ReleaseDatabaseUrl,
                release.ReleaseInfo.SizeNumber,
                release.ReleaseInfo.SizeUnit,
                release.ReleaseInfo.VideoType,
                release.ReleaseInfo.AudioType,
                ExternalInfos = release
                    .ReleaseInfo.ExternalInfos.OrderBy(externalInfo => externalInfo.Id)
                    .Select(externalInfo => new
                    {
                        externalInfo.Id,
                        externalInfo.Type,
                        externalInfo.Title,
                        externalInfo.Urls,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken: cancellationToken);

        return releaseInfos.ToDictionary(
            releaseInfo => releaseInfo.ReleaseId,
            releaseInfo => new ReleaseInfoReadModel(
                releaseInfo.NfoDatabaseClassName,
                releaseInfo.ReleaseName,
                releaseInfo.ReleaseDatabaseUrl,
                releaseInfo.SizeNumber,
                releaseInfo.SizeUnit,
                releaseInfo.VideoType,
                releaseInfo.AudioType,
                releaseInfo
                    .ExternalInfos.Select(externalInfo => new ReleaseExternalInfoReadModel(
                        externalInfo.Id,
                        externalInfo.Type,
                        externalInfo.Title,
                        externalInfo
                            .Urls.Select(url => new ReleaseExternalInfoUrlReadModel(
                                url.Type,
                                url.Url
                            ))
                            .ToList()
                    ))
                    .ToList()
            )
        );
    }

    public async Task<ReleaseMetadataReadModel?> GetReleaseMetadataAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var metadataByReleaseId = await GetReleaseMetadataByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return metadataByReleaseId.GetValueOrDefault(releaseId);
    }

    public async Task<
        IReadOnlyDictionary<int, ReleaseMetadataReadModel>
    > GetReleaseMetadataByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(release =>
                EF.Parameter(releaseIds).Contains(release.Id) && release.Metadata != null
            )
            .Select(release => new
            {
                ReleaseId = release.Id,
                Metadata = new ReleaseMetadataReadModel(
                    release.Metadata!.MetadataDatabaseClassName,
                    release.Metadata.Title,
                    release.Metadata.Genre,
                    release.Metadata.Description,
                    release.Metadata.CoverUrl,
                    release.Metadata.MetadataDatabaseUrl
                ),
            })
            .ToDictionaryAsync(
                release => release.ReleaseId,
                release => release.Metadata,
                cancellationToken
            );
    }

    public async Task<ReleaseNfoReadModel?> GetReleaseNfoAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var nfosByReleaseId = await GetReleaseNfosByReleaseIdAsync([releaseId], cancellationToken);
        return nfosByReleaseId.GetValueOrDefault(releaseId);
    }

    public async Task<IReadOnlyDictionary<int, ReleaseNfoReadModel>> GetReleaseNfosByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(release =>
                EF.Parameter(releaseIds).Contains(release.Id) && release.ReleaseNfo != null
            )
            .Select(release => new
            {
                ReleaseId = release.Id,
                Nfo = new ReleaseNfoReadModel(
                    release.ReleaseNfo!.Id,
                    release.ReleaseNfo.FileName,
                    release.ReleaseNfo.Content,
                    release.ReleaseNfo.IsGenerated
                ),
            })
            .ToDictionaryAsync(
                release => release.ReleaseId,
                release => release.Nfo,
                cancellationToken
            );
    }

    public async Task<
        IReadOnlyList<ReleaseExternalIdentifierReadModel>
    > GetReleaseExternalIdentifiersAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var externalIdentifiersByReleaseId = await GetReleaseExternalIdentifiersByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return externalIdentifiersByReleaseId.GetValueOrDefault(releaseId, []);
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ReleaseExternalIdentifierReadModel>>
    > GetReleaseExternalIdentifiersByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var identifiers = await dbRead
            .ReleaseExternalIdentifiers.Where(identifier =>
                EF.Parameter(releaseIds).Contains(identifier.ReleaseId)
            )
            .OrderBy(identifier => identifier.Type)
            .ThenBy(identifier => identifier.Value)
            .ThenBy(identifier => identifier.Source)
            .Select(identifier => new
            {
                identifier.ReleaseId,
                identifier.Type,
                identifier.Value,
                identifier.Source,
            })
            .ToListAsync(cancellationToken);

        return identifiers
            .GroupBy(identifier => identifier.ReleaseId)
            .ToDictionary(
                releaseGroup => releaseGroup.Key,
                releaseGroup =>
                    (IReadOnlyList<ReleaseExternalIdentifierReadModel>)
                        releaseGroup
                            .GroupBy(identifier => new { identifier.Type, identifier.Value })
                            .Select(group => new ReleaseExternalIdentifierReadModel(
                                group.Key.Type,
                                group.Key.Value,
                                group
                                    .Select(identifier => identifier.Source)
                                    .Distinct()
                                    .Order()
                                    .ToList()
                            ))
                            .ToList()
            );
    }

    public async Task<IReadOnlyList<ReleaseMediaFileReadModel>> GetMediaFilesAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var mediaFilesByReleaseId = await GetMediaFilesByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return mediaFilesByReleaseId.GetValueOrDefault(releaseId, []);
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ReleaseMediaFileReadModel>>
    > GetMediaFilesByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var files = await dbRead
            .ReleaseMediaFiles.Where(file => EF.Parameter(releaseIds).Contains(file.ReleaseId))
            .OrderBy(file => file.RelativePath)
            .Select(file => new
            {
                file.ReleaseId,
                file.Id,
                file.RelativePath,
                file.SizeBytes,
                file.MediaInfoJson,
                file.MediaInfoText,
            })
            .ToListAsync(cancellationToken);

        return files
            .GroupBy(file => file.ReleaseId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<ReleaseMediaFileReadModel>)
                        group
                            .Select(file =>
                                ToMediaFileReadModel(
                                    mediaFileId: file.Id,
                                    relativePath: file.RelativePath,
                                    sizeBytes: file.SizeBytes,
                                    mediaInfoJson: file.MediaInfoJson,
                                    mediaInfoText: file.MediaInfoText
                                )
                            )
                            .ToList()
            );
    }

    public async Task<IReadOnlyList<ReleaseExternalSubtitleReadModel>> GetExternalSubtitlesAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var externalSubtitlesByReleaseId = await GetExternalSubtitlesByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return externalSubtitlesByReleaseId.GetValueOrDefault(releaseId, []);
    }

    public async Task<
        IReadOnlyDictionary<int, IReadOnlyList<ReleaseExternalSubtitleReadModel>>
    > GetExternalSubtitlesByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        var externalSubtitles = await dbRead
            .ReleaseExternalSubtitles.Where(subtitle =>
                EF.Parameter(releaseIds).Contains(subtitle.ReleaseId)
            )
            .OrderBy(subtitle => subtitle.RelativePath)
            .ThenBy(subtitle => subtitle.Id)
            .Select(subtitle => new
            {
                subtitle.ReleaseId,
                subtitle.RelativePath,
                subtitle.Language,
            })
            .ToListAsync(cancellationToken);

        return externalSubtitles
            .GroupBy(subtitle => subtitle.ReleaseId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<ReleaseExternalSubtitleReadModel>)
                        group
                            .Select(subtitle => new ReleaseExternalSubtitleReadModel(
                                subtitle.RelativePath,
                                subtitle.Language
                            ))
                            .ToList()
            );
    }

    public async Task<ReleaseClassificationReadModel?> GetClassificationAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    )
    {
        var classificationsByReleaseId = await GetClassificationsByReleaseIdAsync(
            [releaseId],
            cancellationToken
        );

        return classificationsByReleaseId.GetValueOrDefault(releaseId);
    }

    public async Task<
        IReadOnlyDictionary<int, ReleaseClassificationReadModel>
    > GetClassificationsByReleaseIdAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .Releases.Where(release =>
                EF.Parameter(releaseIds).Contains(release.Id) && release.Classification != null
            )
            .Select(release => new
            {
                ReleaseId = release.Id,
                Classification = new ReleaseClassificationReadModel(
                    release.Classification!.Title,
                    release.Classification.Year,
                    release.Classification.Season,
                    release.Classification.Episode,
                    release.Classification.EpisodeEnd,
                    release.Classification.ContentType,
                    release.Classification.ContentTypeSource,
                    release.Classification.Platform,
                    release.Classification.PlatformSource,
                    release.Classification.Resolution,
                    release.Classification.ResolutionSource,
                    release.Classification.Source,
                    release.Classification.SourceSource,
                    release.Classification.ReleaseGroupToken,
                    release.Classification.PrimaryLanguage,
                    release.Classification.LanguageSource,
                    release.Classification.IsMultiLanguage,
                    release.Classification.ParserVersion,
                    release.Classification.ClassifiedAt
                ),
            })
            .ToDictionaryAsync(
                release => release.ReleaseId,
                release => release.Classification,
                cancellationToken
            );
    }

    public async Task<IReadOnlyList<ArchiveConfigReadModel>> GetArchiveConfigsAsync(
        int releaseId,
        CancellationToken cancellationToken
    )
    {
        var archivers = archiverFactory.GetArchivers();

        var fileExtensionByArchiver = archivers.ToDictionary(
            a => a.ClassName,
            a => a.FileExtension
        );

        var nameByArchiverClassName = archivers.ToDictionary(a => a.ClassName, a => a.Name);

        return await dbRead
            .ArchiveConfigs.AsSplitQuery()
            .Where(a => a.ReleaseId == releaseId)
            .OrderBy(a => a.ArchiverName)
            .Select(a => new ArchiveConfigReadModel(
                a.Id,
                a.ArchiveFilesBasePath,
                a.ArchiverName,
                nameByArchiverClassName[a.ArchiverName],
                a.ArchiveNamePrefix,
                a.ArchivePassword,
                a.ArchiveFileSizeMb,
                a.PackReleaseFolderAsRootFolder,
                a.CreateNonceFile,
                fileExtensionByArchiver[a.ArchiverName],
                a.Name,
                a.Archives.OrderByDescending(ar => ar.Id)
                    .Select(ar => new ArchiveConfigReadModel.ArchiveSummary(
                        ar.Id,
                        ar.CreatedAt,
                        ar.ArchiveState,
                        ar.ArchiveFiles.Count,
                        ar.ErrorMessages,
                        ar.ArchiveStorageFolder != null ? ar.ArchiveStorageFolder.Name : null,
                        ar.ArchiveStorageFolderId != null
                            && ar.ArchiveFiles.Any(af =>
                                af.FullFileName.Substring(0, ar.ArchiveFolderPath.Length + 1)
                                != ar.ArchiveFolderPath + QueryPathSeparator.DirectorySeparator
                            )
                    ))
                    .ToList(),
                a.AdditionalArchiveContents.OrderBy(content => content.Name)
                    .Select(content => new AssignedAdditionalArchiveContentReadModel(
                        content.Id,
                        content.Name,
                        content.Type
                    ))
                    .ToList()
            ))
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<PagedResult<ReleaseUploadReadModel>> SearchUploadsAsync(
        ReleaseUploadSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);

        var uploadsQuery = dbRead.Uploads.Where(u => u.UploadConfig.ReleaseId == query.ReleaseId);

        if (query.UploadConfigId is not null)
        {
            uploadsQuery = uploadsQuery.Where(u => u.UploadConfigId == query.UploadConfigId.Value);
        }

        var totalCount = await uploadsQuery.CountAsync(cancellationToken);

        var uploadsWithoutFileErrors = await uploadsQuery
            .OrderByDescending(u => u.UploadedAt ?? u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(u => new ReleaseUploadReadModel(
                u.Id,
                u.UploadConfig.Name,
                u.HosterRegistrationId != null ? u.HosterRegistration!.Name : null,
                u.UploadConfig.HosterAccountPoolId != null
                    ? u.UploadConfig.HosterAccountPool!.Name
                    : null,
                u.CreatedAt,
                u.UploadedAt,
                u.UploadState,
                u.OnlineState,
                u.PrioritizedAt,
                u.NotFullyOnlineSince,
                u.UploadedFiles.Count,
                u.LinkCrypterContainers.Count
                    + dbRead.LinkCrypterContainerSourceUploads.Count(source =>
                        source.UploadId == u.Id
                        && (
                            source.LinkCrypterContainer.Scope
                                == LinkCrypterContainerScope.ReleaseCollection
                            || source.LinkCrypterContainer.Scope
                                == LinkCrypterContainerScope.ReleaseAllHosters
                        )
                    ),
                false,
                u.UploadState == UploadState.Pending || u.UploadState == UploadState.Uploading,
                u.HosterRegistrationId != null && u.HosterRegistration!.HasUnreadableSecrets,
                u.ErrorMessages,
                u.LinkCrypterContainers.Count(c =>
                    c.State == LinkCrypterContainerState.CreationFailed
                    || c.State == LinkCrypterContainerState.UpdateFailed
                )
                    + dbRead.LinkCrypterContainerSourceUploads.Count(source =>
                        source.UploadId == u.Id
                        && (
                            source.LinkCrypterContainer.Scope
                                == LinkCrypterContainerScope.ReleaseCollection
                            || source.LinkCrypterContainer.Scope
                                == LinkCrypterContainerScope.ReleaseAllHosters
                        )
                        && (
                            source.LinkCrypterContainer.State
                                == LinkCrypterContainerState.CreationFailed
                            || source.LinkCrypterContainer.State
                                == LinkCrypterContainerState.UpdateFailed
                        )
                    ),
                new UploadFileErrorSummary(0, new List<ErrorMessageCount>())
            ))
            .ToListAsync(cancellationToken: cancellationToken);

        var uploadIds = uploadsWithoutFileErrors.Select(upload => upload.UploadId).ToList();
        var fileErrorsByUploadId = await GetFileErrorSummariesAsync(uploadIds, cancellationToken);
        var reuploadableUploadIds = await GetReuploadableUploadIdsAsync(
            uploadIds,
            cancellationToken
        );

        var uploads = uploadsWithoutFileErrors
            .Select(upload =>
                upload with
                {
                    FileErrors = fileErrorsByUploadId.GetValueOrDefault(
                        upload.UploadId,
                        UploadFileErrorSummary.Empty
                    ),
                    CanCreateReupload = reuploadableUploadIds.Contains(upload.UploadId),
                }
            )
            .ToList();

        return new PagedResult<ReleaseUploadReadModel>(uploads, totalCount, pageIndex, pageSize);
    }

    private async Task<HashSet<int>> GetReuploadableUploadIdsAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        var reuploadableUploadIds = await dbRead
            .Uploads.Where(u => uploadIds.Contains(u.Id))
            .Where(UploadExpressions.UploadCanBeManuallyReuploaded)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        return reuploadableUploadIds.ToHashSet();
    }

    private async Task<Dictionary<int, UploadFileErrorSummary>> GetFileErrorSummariesAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        var fileErrorGroups = await dbRead
            .UploadedFiles.Where(f => uploadIds.Contains(f.UploadId) && f.ErrorMessages.Count > 0)
            .GroupBy(f => new { f.UploadId, f.ErrorMessages })
            .Select(g => new UploadedFileErrorGroup(g.Key.UploadId, g.Key.ErrorMessages, g.Count()))
            .ToListAsync(cancellationToken);

        return UploadFileErrorSummary.BuildByUploadId(fileErrorGroups);
    }

    public async Task<bool> UploadExistsAsync(
        int releaseId,
        int uploadId,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead.Uploads.AnyAsync(
            u => u.Id == uploadId && u.UploadConfig.ReleaseId == releaseId,
            cancellationToken
        );
    }

    public async Task<PagedResult<ReleaseUploadLinkReadModel>> SearchUploadLinksAsync(
        ReleaseUploadLinkSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);

        var linksQuery = dbRead.UploadedFiles.Where(f =>
            f.UploadId == query.UploadId && f.Upload.UploadConfig.ReleaseId == query.ReleaseId
        );

        if (query.OnlineState is not null)
        {
            linksQuery = linksQuery.Where(f => f.OnlineState == query.OnlineState.Value);
        }

        if (query.OnlyWithErrors)
        {
            linksQuery = linksQuery.Where(f => f.ErrorMessages.Count > 0);
        }

        var totalCount = await linksQuery.CountAsync(cancellationToken);

        var links = await linksQuery
            .OrderBy(f =>
                f.ArchiveFile != null ? f.ArchiveFile.FullFileName : f.VideoFileRelativePath
            )
            .ThenBy(f => f.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(f => new ReleaseUploadLinkReadModel(
                f.ArchiveFile != null ? f.ArchiveFile.FullFileName : f.VideoFileRelativePath!,
                f.HosterFileLink,
                f.HosterEmbedLink,
                f.OnlineState,
                f.CheckedAt,
                f.ErrorMessages,
                f.DownloadCount
            ))
            .ToListAsync(cancellationToken: cancellationToken);

        return new PagedResult<ReleaseUploadLinkReadModel>(links, totalCount, pageIndex, pageSize);
    }

    public async Task<int> CountUploadLinksWithErrorsAsync(
        int releaseId,
        int uploadId,
        OnlineState? onlineState = null,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead.UploadedFiles.CountAsync(
            f =>
                f.UploadId == uploadId
                && f.Upload.UploadConfig.ReleaseId == releaseId
                && f.ErrorMessages.Count > 0
                && (onlineState == null || f.OnlineState == onlineState),
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<string>> GetUploadLinksAsync(
        int releaseId,
        int uploadId,
        OnlineState? onlineState = null,
        CancellationToken cancellationToken = default
    )
    {
        var linksQuery = dbRead.UploadedFiles.Where(f =>
            f.UploadId == uploadId && f.Upload.UploadConfig.ReleaseId == releaseId
        );

        if (onlineState is not null)
        {
            linksQuery = linksQuery.Where(f => f.OnlineState == onlineState.Value);
        }

        return await linksQuery
            .OrderBy(f =>
                f.ArchiveFile != null ? f.ArchiveFile.FullFileName : f.VideoFileRelativePath
            )
            .ThenBy(f => f.Id)
            .Select(f => f.HosterFileLink)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async IAsyncEnumerable<ReleaseLinkExportReadModel> StreamLinksForExportAsync(
        OnlineState? uploadOnlineState,
        IReadOnlyList<int>? releaseIds,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        var linksQuery = dbRead.UploadedFiles.Where(f =>
            f.Upload.UploadState == UploadState.Completed
            && !string.IsNullOrWhiteSpace(f.HosterFileLink)
        );

        if (uploadOnlineState is not null)
        {
            linksQuery = linksQuery.Where(f => f.Upload.OnlineState == uploadOnlineState.Value);
        }

        if (releaseIds is not null)
        {
            linksQuery = linksQuery.Where(f =>
                EF.Parameter(releaseIds).Contains(f.Upload.UploadConfig.ReleaseId)
            );
        }

        var links = linksQuery
            .OrderBy(f => f.Upload.UploadConfig.Release.Name)
            .ThenBy(f => f.UploadId)
            .ThenBy(f =>
                f.ArchiveFile != null ? f.ArchiveFile.FullFileName : f.VideoFileRelativePath
            )
            .ThenBy(f => f.Id)
            .Select(f => new ReleaseLinkExportReadModel(
                ReleaseName: f.Upload.UploadConfig.Release.Name,
                ReleaseGroupName: f.Upload.UploadConfig.Release.ReleaseGroup.Name,
                HosterName: f.Upload.HosterRegistration != null ? f.Upload.HosterRegistration.Name
                    : f.Upload.UploadConfig.HosterRegistration != null
                        ? f.Upload.UploadConfig.HosterRegistration.Name
                    : f.Upload.UploadConfig.HosterAccountPool!.Name,
                UploadId: f.UploadId,
                UploadOnlineState: f.Upload.OnlineState,
                FileName: f.ArchiveFile != null
                    ? f.ArchiveFile.FullFileName
                    : f.VideoFileRelativePath!,
                Link: f.HosterFileLink,
                EmbedLink: f.HosterEmbedLink,
                LinkOnlineState: f.OnlineState,
                CheckedAt: f.CheckedAt,
                ArchivePassword: f.Upload.Archive != null
                    ? f.Upload.Archive.ArchiveConfig.ArchivePassword
                    : null
            ))
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken);

        await foreach (var link in links)
        {
            yield return link with
            {
                FileName = Path.GetFileName(link.FileName),
            };
        }
    }

    public async Task<
        IReadOnlyList<ReleaseUploadContainerLinkReadModel>
    > GetUploadContainerLinksAsync(
        int releaseId,
        int uploadId,
        CancellationToken cancellationToken = default
    )
    {
        var linkCryptersByClassName = linkCrypterFactory
            .GetLinkCrypters()
            .ToDictionary(l => l.ClassName);

        var containers = await dbRead
            .LinkCrypterContainers.Where(c =>
                c.Scope == LinkCrypterContainerScope.Release
                && c.UploadId == uploadId
                && c.Upload!.UploadConfig.ReleaseId == releaseId
            )
            .Select(c => new
            {
                c.Id,
                LinkCrypterRegistrationName = c.LinkCrypterRegistration.Name,
                LinkCrypterClassName = c.LinkCrypterRegistration.LinkCrypterClassName,
                c.ContainerUrl,
                c.StatusImageId,
                c.Scope,
                c.State,
                c.CreatedAt,
                c.EnableCaptcha,
                c.EnableContainerDownload,
                c.EnableClickAndLoad,
                HasActiveLinkCrypterConfig = c.UploadConfigLinkCrypter != null
                    && c.UploadConfigLinkCrypter.LinkCrypterRegistration.IsActive,
                Errors = c.Errors,
            })
            .ToListAsync(cancellationToken: cancellationToken);

        var collectionContainers = await dbRead
            .LinkCrypterContainerSourceUploads.Where(source =>
                source.UploadId == uploadId
                && source.Upload.UploadConfig.ReleaseId == releaseId
                && (
                    source.LinkCrypterContainer.Scope == LinkCrypterContainerScope.ReleaseCollection
                    || source.LinkCrypterContainer.Scope
                        == LinkCrypterContainerScope.ReleaseAllHosters
                )
            )
            .Select(source => new
            {
                source.LinkCrypterContainer.Id,
                LinkCrypterRegistrationName = source
                    .LinkCrypterContainer
                    .LinkCrypterRegistration
                    .Name,
                LinkCrypterClassName = source
                    .LinkCrypterContainer
                    .LinkCrypterRegistration
                    .LinkCrypterClassName,
                source.LinkCrypterContainer.ContainerUrl,
                source.LinkCrypterContainer.StatusImageId,
                source.LinkCrypterContainer.Scope,
                source.LinkCrypterContainer.State,
                source.LinkCrypterContainer.CreatedAt,
                source.LinkCrypterContainer.EnableCaptcha,
                source.LinkCrypterContainer.EnableContainerDownload,
                source.LinkCrypterContainer.EnableClickAndLoad,
                HasActiveLinkCrypterConfig = source
                    .LinkCrypterContainer
                    .LinkCrypterRegistration
                    .IsActive
                    && (
                        source.LinkCrypterContainer.Scope
                        == LinkCrypterContainerScope.ReleaseCollection
                            ? source.LinkCrypterContainer.CollectionUploadSlot!.UploadConfigs.Any(
                                uploadConfig =>
                                    uploadConfig.LinkCrypters.Any(linkCrypter =>
                                        linkCrypter.ContainerScope
                                            == LinkCrypterContainerScope.ReleaseCollection
                                        && linkCrypter.LinkCrypterRegistrationId
                                            == source.LinkCrypterContainer.LinkCrypterRegistrationId
                                    )
                            )
                            : source.LinkCrypterContainer.Release!.UploadConfigs.Any(uploadConfig =>
                                uploadConfig.LinkCrypters.Any(linkCrypter =>
                                    linkCrypter.ContainerScope
                                        == LinkCrypterContainerScope.ReleaseAllHosters
                                    && linkCrypter.LinkCrypterRegistrationId
                                        == source.LinkCrypterContainer.LinkCrypterRegistrationId
                                )
                            )
                    ),
                Errors = source.LinkCrypterContainer.Errors,
            })
            .ToListAsync(cancellationToken: cancellationToken);

        return containers
            .Concat(collectionContainers)
            .OrderBy(container => container.LinkCrypterRegistrationName)
            .ThenBy(container => container.CreatedAt)
            .Select(container => new ReleaseUploadContainerLinkReadModel(
                Id: container.Id,
                LinkCrypterRegistrationName: container.LinkCrypterRegistrationName,
                LinkCrypterClassName: container.LinkCrypterClassName,
                ContainerUrl: container.ContainerUrl,
                StatusImageId: container.StatusImageId,
                Scope: container.Scope,
                State: container.State,
                CreatedAt: container.CreatedAt,
                EnableCaptcha: container.EnableCaptcha,
                EnableContainerDownload: container.EnableContainerDownload,
                EnableClickAndLoad: container.EnableClickAndLoad,
                SupportsCaptcha: linkCryptersByClassName[
                    container.LinkCrypterClassName
                ].SupportsCaptcha,
                SupportsContainerDownload: linkCryptersByClassName[
                    container.LinkCrypterClassName
                ].SupportsContainerDownload,
                SupportsClickAndLoad: linkCryptersByClassName[
                    container.LinkCrypterClassName
                ].SupportsClickAndLoad,
                HasActiveLinkCrypterConfig: container.HasActiveLinkCrypterConfig,
                Errors: container.Errors
            ))
            .ToList();
    }

    private static ReleaseMediaFileReadModel ToMediaFileReadModel(
        int mediaFileId,
        string relativePath,
        long sizeBytes,
        string mediaInfoJson,
        string mediaInfoText
    )
    {
        var metadata = MediaInfoOutputParser.Parse(mediaInfoJson);

        return new ReleaseMediaFileReadModel(
            mediaFileId,
            relativePath,
            sizeBytes,
            metadata?.ContainerFormat,
            metadata?.Duration,
            metadata?.VideoStream is null
                ? null
                : new ReleaseVideoStreamReadModel(
                    metadata.VideoStream.Index,
                    metadata.VideoStream.Codec,
                    metadata.VideoStream.CodecProfile,
                    metadata.VideoStream.IsDefault,
                    metadata.VideoStream.Language,
                    metadata.VideoStream.Title,
                    metadata.VideoStream.Width,
                    metadata.VideoStream.Height,
                    metadata.VideoStream.Fps,
                    metadata.VideoStream.PixelFormat,
                    metadata.VideoStream.BitrateKbps,
                    metadata.VideoStream.RateControl
                ),
            metadata
                ?.AudioStreams.Select(stream => new ReleaseAudioStreamReadModel(
                    stream.Index,
                    stream.Codec,
                    stream.CodecProfile,
                    stream.IsDefault,
                    stream.Language,
                    stream.Title,
                    stream.SampleRate,
                    stream.ChannelLayout,
                    stream.Channels,
                    stream.BitrateKbps
                ))
                .ToList()
                ?? [],
            metadata
                ?.SubtitleStreams.Select(stream => new ReleaseSubtitleStreamReadModel(
                    stream.Index,
                    stream.Codec,
                    stream.CodecId,
                    stream.IsDefault,
                    stream.Forced,
                    stream.Language,
                    stream.Title
                ))
                .ToList()
                ?? [],
            mediaInfoText
        );
    }

    private static Expression<Func<Release, ReleaseReadModel>> ToReleaseReadModel()
    {
        return entity => new ReleaseReadModel(
            entity.Id,
            entity.Name,
            entity.ReleaseType,
            entity.ReleaseContentType,
            entity.PrimaryLanguageCode,
            entity.ReleaseGroupId,
            entity.ReleaseGroup.Name,
            entity.ReleaseFolderPath,
            entity.UploadConfigs.Count,
            entity
                .UploadConfigs.Where(uc => uc.Uploads.Any(u => u.OnlineState == OnlineState.Online))
                .Distinct()
                .Count(),
            entity.ExcludeFromAutoCleanup,
            entity.UploadsPostedAt,
            entity
                .UploadConfigs.AsQueryable()
                .Where(UploadTargetExpressions.UploadConfigHasActiveHosterRegistration)
                .Any(uc => !uc.Uploads.Any()),
            entity.CreateScreenshots,
            entity.ScreenshotCount,
            entity.CreateScreenshotGrid,
            entity.ScreenshotGridColumns,
            entity.ScreenshotGridRows
        );
    }

    private async Task<IQueryable<Release>> ApplyReleaseSearchAsync(
        ReleaseSearchQuery query,
        CancellationToken cancellationToken
    )
    {
        var releases = ApplyReleaseSearch(dbRead.Releases, query);
        var downloadLink = SearchTextPatterns.TrimOrNullWhenEmpty(query.DownloadLink);

        if (downloadLink is null)
        {
            return releases;
        }

        var releaseIdsWithDownloadLink = await GetReleaseIdsWithDownloadLinkAsync(
            downloadLink,
            cancellationToken
        );

        return releases.Where(r => EF.Parameter(releaseIdsWithDownloadLink).Contains(r.Id));
    }

    private async Task<List<int>> GetReleaseIdsWithDownloadLinkAsync(
        string downloadLink,
        CancellationToken cancellationToken
    )
    {
        if (IsFullHttpLink(downloadLink))
        {
            return await dbRead
                .UploadedFiles.Where(file => file.HosterFileLink == downloadLink)
                .Select(file => file.Upload.UploadConfig.ReleaseId)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        var linkContainsText = CreateLinkContainsTextPredicate(downloadLink);

        return await dbRead
            .Releases.Where(r =>
                r.UploadConfigs.Any(config =>
                    config.Uploads.Any(upload =>
                        upload.UploadedFiles.AsQueryable().Any(linkContainsText)
                    )
                )
            )
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);
    }

    private Expression<Func<UploadedFile, bool>> CreateLinkContainsTextPredicate(string text)
    {
        var pattern = SearchTextPatterns.ToContainsPattern(text);

        return dbRead.Database.IsNpgsql()
            ? file => EF.Functions.ILike(file.HosterFileLink, pattern)
            : file => EF.Functions.Like(file.HosterFileLink, pattern);
    }

    private static bool IsFullHttpLink(string downloadLink)
    {
        return downloadLink.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || downloadLink.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    private IQueryable<Release> ApplyReleaseSearch(
        IQueryable<Release> releases,
        ReleaseSearchQuery query
    )
    {
        var searchTerm = SearchTextPatterns.TrimOrNullWhenEmpty(query.SearchTerm);

        if (searchTerm is not null)
        {
            var pattern = SearchTextPatterns.ToLowerCaseContainsPattern(searchTerm);

            releases = releases.Where(r =>
                EF.Functions.Like(r.Name.ToLower(), pattern)
                || (
                    r.ReleaseFolderPath != null
                    && EF.Functions.Like(r.ReleaseFolderPath.ToLower(), pattern)
                )
            );
        }

        if (query.OnlineState is not null)
        {
            releases = releases.Where(r => r.OnlineState == query.OnlineState.Value);
        }

        if (query.ReleaseType is not null)
        {
            releases = releases.Where(r => r.ReleaseType == query.ReleaseType.Value);
        }

        if (query.ReleaseContentType is not null)
        {
            releases = releases.Where(r => r.ReleaseContentType == query.ReleaseContentType.Value);
        }

        if (query.PrimaryLanguageCode is not null)
        {
            var primaryLanguageCode = query.PrimaryLanguageCode.Trim().ToLowerInvariant();
            releases =
                primaryLanguageCode.Length == 0
                    ? releases.Where(r => r.PrimaryLanguageCode == null)
                    : releases.Where(r => r.PrimaryLanguageCode == primaryLanguageCode);
        }

        if (query.HosterRegistrationId is not null)
        {
            releases = releases.Where(r =>
                r.UploadConfigs.Any(u =>
                    u.HosterRegistrationId == query.HosterRegistrationId.Value
                    || (
                        u.HosterAccountPoolId != null
                        && u.HosterAccountPool!.Members.Any(member =>
                            member.HosterRegistrationId == query.HosterRegistrationId.Value
                        )
                    )
                )
            );
        }

        var archiverName = SearchTextPatterns.TrimOrNullWhenEmpty(query.ArchiverName);

        if (archiverName is not null)
        {
            releases = releases.Where(r =>
                r.ArchiveConfigs.Any(a => a.ArchiverName == archiverName)
            );
        }

        if (query.LinkCrypterRegistrationId is not null)
        {
            releases = releases.Where(r =>
                r.UploadConfigs.Any(u =>
                    u.LinkCrypters.Any(l =>
                        l.LinkCrypterRegistrationId == query.LinkCrypterRegistrationId.Value
                    )
                )
            );
        }

        if (query.ReleaseGroupId is not null)
        {
            releases = releases.Where(r => r.ReleaseGroupId == query.ReleaseGroupId.Value);
        }

        if (query.InPostQueue is not null)
        {
            releases = releases.Where(
                query.InPostQueue.Value ? IsReadyForPostQueue : IsNotReadyForPostQueue
            );
        }

        if (query.FailureKind is ReleaseFailureKind.ImageUploadFailed)
        {
            releases = releases.Where(r =>
                r.ImageUploadConfigs.Any(config =>
                    config.ImageUploads.Any(upload => upload.UploadState == UploadState.Failed)
                )
            );
        }

        if (query.FailureKind is ReleaseFailureKind.LinkCrypterContainerFailed)
        {
            var failedContainers = dbRead.LinkCrypterContainers.Where(container =>
                container.State == LinkCrypterContainerState.CreationFailed
                || container.State == LinkCrypterContainerState.UpdateFailed
            );

            var releaseIdsWithFailedContainer = failedContainers
                .Where(container => container.UploadId != null)
                .Select(container => container.Upload!.UploadConfig.ReleaseId)
                .Concat(
                    failedContainers
                        .Where(container => container.ReleaseId != null)
                        .Select(container => container.ReleaseId!.Value)
                );

            releases = releases.Where(r => releaseIdsWithFailedContainer.Contains(r.Id));
        }

        var postedLocationUrl = SearchTextPatterns.TrimOrNullWhenEmpty(query.PostedLocationUrl);

        if (postedLocationUrl is not null)
        {
            var pattern = SearchTextPatterns.ToLowerCaseContainsPattern(postedLocationUrl);
            releases = releases.Where(r =>
                r.PostedLocations.Any(location =>
                    EF.Functions.Like(location.Url.ToLower(), pattern)
                )
            );
        }

        var archiveFileName = SearchTextPatterns.TrimOrNullWhenEmpty(query.ArchiveFileName);

        if (archiveFileName is not null)
        {
            var pattern = SearchTextPatterns.ToLowerCaseContainsPattern(archiveFileName);
            releases = releases.Where(r =>
                r.ArchiveConfigs.Any(config =>
                    config.Archives.Any(archive =>
                        archive.ArchiveFiles.Any(file =>
                            EF.Functions.Like(file.FullFileName.ToLower(), pattern)
                        )
                    )
                )
            );
        }

        var uploadId = SearchTextPatterns.TrimOrNullWhenEmpty(query.UploadId);

        if (uploadId is not null)
        {
            if (
                SearchTextPatterns.ParseIdWithOptionalHashPrefix(uploadId) is not { } parsedUploadId
            )
            {
                return releases.Where(_ => false);
            }

            releases = releases.Where(r =>
                r.UploadConfigs.Any(config =>
                    config.Uploads.Any(upload => upload.Id == parsedUploadId)
                )
            );
        }

        return releases;
    }

    private static IOrderedQueryable<Release> ApplyReleaseSortOrder(
        IQueryable<Release> releases,
        ReleaseSearchSortOrder sortOrder
    )
    {
        return sortOrder switch
        {
            ReleaseSearchSortOrder.NameAscending => releases.OrderBy(r => r.Name).ThenBy(r => r.Id),
            ReleaseSearchSortOrder.CreatedAtDescending => releases
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id),
            ReleaseSearchSortOrder.UploadsPostedAtDescending => releases
                .OrderBy(r => r.UploadsPostedAt == null)
                .ThenByDescending(r => r.UploadsPostedAt)
                .ThenBy(r => r.Name)
                .ThenBy(r => r.Id),
            ReleaseSearchSortOrder.OfflineUploadConfigCountDescending => releases
                .OrderByDescending(r =>
                    r.UploadConfigs.Count(uc =>
                        !uc.Uploads.Any(u => u.OnlineState == OnlineState.Online)
                    )
                )
                .ThenBy(r => r.Name)
                .ThenBy(r => r.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(sortOrder), sortOrder, null),
        };
    }
}
