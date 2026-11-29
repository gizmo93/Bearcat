using System.Linq.Expressions;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.ManageUploads.Dto;
using Bearcat.Domain.UseCases.ManageUploads.ReadModels;
using Bearcat.Domain.UseCases.ManageUploads.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class UploadReadRepository(IBearcatReadDbContext dbRead) : IUploadReadRepository
{
    public async Task<PagedResult<UploadReadModel>> SearchUploadsAsync(
        UploadSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 5, 100);
        var pageIndex = Math.Max(0, query.PageIndex);

        var uploadsQuery = dbRead.Uploads.AsQueryable();

        if (query.UploadedAfter is not null)
        {
            uploadsQuery = uploadsQuery.Where(u =>
                u.UploadedAt != null && u.UploadedAt > query.UploadedAfter.Value
            );
        }

        if (query.UploadState is not null)
        {
            uploadsQuery = uploadsQuery.Where(u => u.UploadState == query.UploadState.Value);
        }

        if (query.OnlineState is not null)
        {
            uploadsQuery = uploadsQuery.Where(u => u.OnlineState == query.OnlineState.Value);
        }

        if (query.HosterRegistrationId is not null)
        {
            uploadsQuery = uploadsQuery.Where(u =>
                u.HosterRegistrationId == query.HosterRegistrationId.Value
            );
        }

        if (query.ReleaseId is not null)
        {
            uploadsQuery = uploadsQuery.Where(u =>
                u.UploadConfig.ReleaseId == query.ReleaseId.Value
            );
        }

        if (query.ReleaseGroupId is not null)
        {
            uploadsQuery = uploadsQuery.Where(u =>
                u.UploadConfig.Release.ReleaseGroupId == query.ReleaseGroupId.Value
            );
        }

        var searchTerm = SearchTextPatterns.TrimOrNullWhenEmpty(query.SearchTerm);

        if (searchTerm is not null)
        {
            uploadsQuery = ApplySearchTerm(uploadsQuery, searchTerm);
        }

        var totalCount = await uploadsQuery.CountAsync(cancellationToken);

        var orderedQuery = query.UploadedAfter is not null
            ? uploadsQuery.OrderBy(u => u.UploadedAt).ThenBy(u => u.Id)
            : uploadsQuery.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id);

        var uploadRows = await orderedQuery
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(ToRow)
            .ToListAsync(cancellationToken: cancellationToken);

        var uploadIds = uploadRows.Select(row => row.UploadId).ToList();
        var fileErrorsByUploadId = await GetFileErrorSummariesAsync(uploadIds, cancellationToken);
        var reuploadableUploadIds = await GetReuploadableUploadIdsAsync(
            uploadIds,
            cancellationToken
        );

        var uploads = uploadRows
            .Select(row => ToReadModel(row, fileErrorsByUploadId, reuploadableUploadIds))
            .ToList();

        return new PagedResult<UploadReadModel>(uploads, totalCount, pageIndex, pageSize);
    }

    public async Task<UploadReadModel?> GetUploadAsync(
        int uploadId,
        CancellationToken cancellationToken = default
    )
    {
        var uploadRow = await dbRead
            .Uploads.Where(u => u.Id == uploadId)
            .Select(ToRow)
            .SingleOrDefaultAsync(cancellationToken);

        if (uploadRow is null)
        {
            return null;
        }

        var fileErrorsByUploadId = await GetFileErrorSummariesAsync([uploadId], cancellationToken);
        var reuploadableUploadIds = await GetReuploadableUploadIdsAsync(
            [uploadId],
            cancellationToken
        );

        return ToReadModel(uploadRow, fileErrorsByUploadId, reuploadableUploadIds);
    }

    public async Task<IReadOnlyList<RunningUploadReadModel>> GetRunningUploadsAsync(
        CancellationToken cancellationToken = default
    )
    {
        var uploadIsReupload = UploadExpressions.UploadIsReupload(dbRead);

        var uploads = await dbRead
            .Uploads.Where(u =>
                u.UploadState == UploadState.Pending
                || u.UploadState == UploadState.Uploading
                || u.UploadState == UploadState.CancellationRequested
            )
            .Select(u => new
            {
                u.Id,
                u.UploadConfig.ReleaseId,
                ReleaseName = u.UploadConfig.Release.Name,
                UploadConfigName = u.UploadConfig.Name,
                HosterRegistrationName = u.HosterRegistrationId != null
                    ? u.HosterRegistration!.Name
                    : null,
                HosterAccountPoolName = u.UploadConfig.HosterAccountPoolId != null
                    ? u.UploadConfig.HosterAccountPool!.Name
                    : null,
                u.UploadState,
                u.PrioritizedAt,
                IsReupload = dbRead
                    .Uploads.Where(otherUpload => otherUpload.Id == u.Id)
                    .Any(uploadIsReupload),
                ArchiveFiles = dbRead
                    .ArchiveFiles.Where(af => af.ArchiveId == u.ArchiveId)
                    .Select(af => new { af.Id, af.FullFileName })
                    .ToList(),
                UploadedFiles = u
                    .UploadedFiles.Select(uf => new
                    {
                        uf.Id,
                        uf.ArchiveFileId,
                        uf.VideoFileRelativePath,
                        uf.OnlineState,
                    })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        return uploads
            .Select(upload =>
            {
                var archiveFiles = upload
                    .ArchiveFiles.OrderBy(
                        archiveFile => archiveFile.FullFileName,
                        StringComparer.Ordinal
                    )
                    .Select(archiveFile => new RunningUploadReadModel.FileReadModel(
                        archiveFile.FullFileName,
                        upload
                            .UploadedFiles.Where(uploadedFile =>
                                uploadedFile.ArchiveFileId == archiveFile.Id
                            )
                            .OrderBy(uploadedFile => uploadedFile.Id)
                            .Select(uploadedFile => (OnlineState?)uploadedFile.OnlineState)
                            .FirstOrDefault()
                    ));
                var videoFiles = upload
                    .UploadedFiles.Where(uploadedFile =>
                        uploadedFile.VideoFileRelativePath is not null
                    )
                    .OrderBy(uploadedFile => uploadedFile.Id)
                    .GroupBy(uploadedFile => uploadedFile.VideoFileRelativePath!)
                    .Select(group => new RunningUploadReadModel.FileReadModel(
                        group.Key,
                        group.First().OnlineState
                    ));

                return new RunningUploadReadModel(
                    UploadId: upload.Id,
                    ReleaseId: upload.ReleaseId,
                    ReleaseName: upload.ReleaseName,
                    UploadConfigName: upload.UploadConfigName,
                    HosterRegistrationName: upload.HosterRegistrationName,
                    HosterAccountPoolName: upload.HosterAccountPoolName,
                    UploadState: upload.UploadState,
                    PrioritizedAt: upload.PrioritizedAt,
                    IsReupload: upload.IsReupload,
                    Files: [.. archiveFiles, .. videoFiles]
                );
            })
            .ToList();
    }

    private static IQueryable<Upload> ApplySearchTerm(IQueryable<Upload> uploads, string searchTerm)
    {
        var pattern = SearchTextPatterns.ToLowerCaseContainsPattern(searchTerm);
        var uploadId = SearchTextPatterns.ParseIdWithOptionalHashPrefix(searchTerm);

        return uploads.Where(u =>
            u.Id == uploadId
            || EF.Functions.Like(u.UploadConfig.Release.Name.ToLower(), pattern)
            || u.UploadedFiles.Any(file =>
                EF.Functions.Like(file.HosterFileLink.ToLower(), pattern)
            )
        );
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

    private sealed record UploadRow(
        int UploadId,
        int ReleaseId,
        string ReleaseName,
        int UploadConfigId,
        string UploadConfigName,
        int? HosterRegistrationId,
        string? HosterRegistrationName,
        int? HosterAccountPoolId,
        string? HosterAccountPoolName,
        DateTime CreatedAt,
        DateTime? UploadedAt,
        UploadState UploadState,
        OnlineState OnlineState,
        DateTime? NotFullyOnlineSince,
        DateTime? FullyOfflineSince,
        int LinkCount,
        List<string> ErrorMessages,
        int? ArchiveId
    );

    private static readonly Expression<Func<Upload, UploadRow>> ToRow = u => new UploadRow(
        u.Id,
        u.UploadConfig.ReleaseId,
        u.UploadConfig.Release.Name,
        u.UploadConfigId,
        u.UploadConfig.Name,
        u.HosterRegistrationId,
        u.HosterRegistrationId != null ? u.HosterRegistration!.Name : null,
        u.UploadConfig.HosterAccountPoolId,
        u.UploadConfig.HosterAccountPoolId != null ? u.UploadConfig.HosterAccountPool!.Name : null,
        u.CreatedAt,
        u.UploadedAt,
        u.UploadState,
        u.OnlineState,
        u.NotFullyOnlineSince,
        u.FullyOfflineSince,
        u.UploadedFiles.Count,
        u.ErrorMessages,
        u.ArchiveId
    );

    private static UploadReadModel ToReadModel(
        UploadRow row,
        Dictionary<int, UploadFileErrorSummary> fileErrorsByUploadId,
        HashSet<int> reuploadableUploadIds
    )
    {
        return new UploadReadModel(
            row.UploadId,
            row.ReleaseId,
            row.ReleaseName,
            row.UploadConfigId,
            row.UploadConfigName,
            row.HosterRegistrationId,
            row.HosterRegistrationName,
            row.HosterAccountPoolId,
            row.HosterAccountPoolName,
            row.CreatedAt,
            row.UploadedAt,
            row.UploadState,
            row.OnlineState,
            row.NotFullyOnlineSince,
            row.FullyOfflineSince,
            row.LinkCount,
            row.ErrorMessages,
            row.ArchiveId,
            fileErrorsByUploadId.GetValueOrDefault(row.UploadId, UploadFileErrorSummary.Empty),
            reuploadableUploadIds.Contains(row.UploadId)
        );
    }
}
