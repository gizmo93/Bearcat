using Bearcat.Abstractions.Security;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageUploads.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class UploadFilesRepository(
    IBearcatWriteDbContext dbWrite,
    IBearcatReadDbContext dbRead,
    ISecretProtector secretProtector
) : IUploadFilesRepository
{
    public async Task<IReadOnlyList<Upload>> GetPendingUploadsAsync(
        IReadOnlySet<int> uploadIdsToExclude,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Uploads.AsSplitQuery()
            .Include(u => u.UploadedFiles)
            .Include(u => u.HosterRegistration)
            .Include(u => u.UploadConfig)
                .ThenInclude(uc => uc.Release)
            .Include(u => u.UploadConfig)
                .ThenInclude(uc => uc.HosterAccountPool!)
                    .ThenInclude(pool => pool.Members)
                        .ThenInclude(member => member.HosterRegistration)
            .Include(u => u.Archive)
                .ThenInclude(a => a!.ArchiveFiles)
            .Where(u =>
                !uploadIdsToExclude.Contains(u.Id)
                && u.UploadState == UploadState.Pending
                && (
                    u.HosterRegistrationId == null
                    || u.HosterRegistration!.IsActive
                    || (u.UploadConfig.HosterAccountPoolId != null && !u.UploadedFiles.Any())
                )
            )
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<int>> GetReuploadIdsAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        var reuploadIds = await dbRead
            .Uploads.Where(upload => uploadIds.Contains(upload.Id))
            .Where(UploadExpressions.UploadIsReupload(dbRead))
            .Select(upload => upload.Id)
            .ToListAsync(cancellationToken);

        return reuploadIds.ToHashSet();
    }

    public async Task<IReadOnlyDictionary<int, long>> GetReleaseDownloadCountByUploadIdAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        var releaseDownloadCount = UploadExpressions.BuildReleaseDownloadCount(dbRead);

        return await dbRead
            .Uploads.Where(upload => uploadIds.Contains(upload.Id))
            .Select(upload => new
            {
                upload.Id,
                ReleaseDownloadCount = dbRead
                    .Uploads.Where(otherUpload => otherUpload.Id == upload.Id)
                    .Select(releaseDownloadCount)
                    .First(),
            })
            .ToDictionaryAsync(
                upload => upload.Id,
                upload => upload.ReleaseDownloadCount,
                cancellationToken
            );
    }

    public async Task<IReadOnlyDictionary<int, DateTime?>> GetPrioritizedAtByUploadIdAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        return await dbRead
            .Uploads.Where(upload => uploadIds.Contains(upload.Id))
            .Select(upload => new { upload.Id, upload.PrioritizedAt })
            .ToDictionaryAsync(
                upload => upload.Id,
                upload => upload.PrioritizedAt,
                cancellationToken
            );
    }

    public async Task<IReadOnlyList<Upload>> GetOrphanedUploadsAsync(
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Uploads.Where(u => u.UploadState == UploadState.Uploading)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetCancellationRequestedUploadIdsAsync(
        CancellationToken cancellationToken
    )
    {
        return await dbRead
            .Uploads.Where(u => u.UploadState == UploadState.CancellationRequested)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsCancellationRequestedAsync(
        int uploadId,
        CancellationToken cancellationToken
    )
    {
        return await dbRead.Uploads.AnyAsync(
            u => u.Id == uploadId && u.UploadState == UploadState.CancellationRequested,
            cancellationToken
        );
    }

    public async Task<Upload?> GetUploadByIdAsync(int uploadId, CancellationToken cancellationToken)
    {
        var trackedUpload = dbWrite
            .ChangeTracker.Entries<Upload>()
            .FirstOrDefault(e => e.Entity.Id == uploadId);

        if (trackedUpload is not null)
        {
            await trackedUpload.ReloadAsync(cancellationToken);
            return trackedUpload.State == EntityState.Detached ? null : trackedUpload.Entity;
        }

        return await dbWrite.Uploads.FirstOrDefaultAsync(u => u.Id == uploadId, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, string>> GetConfigByHosterRegistrationId(
        CancellationToken cancellationToken
    )
    {
        var configs = await dbWrite
            .HosterRegistrations.Where(h => h.IsActive)
            .ToDictionaryAsync(h => h.Id, h => h.SerializedConfig, cancellationToken);

        return configs.ToDictionary(
            config => config.Key,
            config => secretProtector.Unprotect(config.Value)
        );
    }

    public async Task<
        IReadOnlyDictionary<string, HosterUploadConcurrencyInfo>
    > GetConfigByHosterClassName(CancellationToken cancellationToken)
    {
        var registrations = await dbWrite
            .HosterRegistrations.Where(h => h.IsActive)
            .Select(h => new
            {
                h.Id,
                h.HosterClassName,
                h.SerializedConfig,
                h.MaxParallelUploadsOverride,
                h.UploadProxySelection,
                h.UploadProxyServerId,
            })
            .ToListAsync(cancellationToken);

        return registrations
            .DistinctBy(r => r.HosterClassName)
            .ToDictionary(
                r => r.HosterClassName,
                r => new HosterUploadConcurrencyInfo(
                    r.Id,
                    secretProtector.Unprotect(r.SerializedConfig),
                    r.MaxParallelUploadsOverride,
                    r.UploadProxySelection,
                    r.UploadProxyServerId
                )
            );
    }

    public async Task<HosterRegistration> GetHosterRegistrationByIdAsync(
        int hosterRegistrationId,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite.HosterRegistrations.FirstAsync(
            h => h.Id == hosterRegistrationId,
            cancellationToken
        );
    }

    public async Task<bool> HasUnresolvedNotificationForUploadAsync(
        int uploadId,
        NotificationKind kind,
        CancellationToken cancellationToken
    )
    {
        return await dbRead.Notifications.AnyAsync(
            n => n.UploadId == uploadId && n.NotificationKind == kind && n.ResolvedAt == null,
            cancellationToken
        );
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        return await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public void ClearChangeTracker()
    {
        dbWrite.ChangeTracker.Clear();
    }
}
