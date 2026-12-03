using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageArchives.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ArchiveCreationRepository(IBearcatWriteDbContext dbWrite) : IArchiveCreationRepository
{
    public async Task<IReadOnlyList<Upload>> GetUploadsWithoutArchiveAsync(
        CancellationToken cancellationToken
    )
    {
        return await QueryUploadsWithoutArchive().ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<Upload>> GetUploadsWithoutArchiveAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    )
    {
        return await QueryUploadsWithoutArchive()
            .Where(u => uploadIds.Contains(u.Id))
            .ToListAsync(cancellationToken: cancellationToken);
    }

    private IQueryable<Upload> QueryUploadsWithoutArchive()
    {
        return dbWrite
            .Uploads.Include(u => u.UploadConfig)
                .ThenInclude(u => u.ArchiveConfig)
                    .ThenInclude(a => a!.Release)
            .Include(u => u.UploadConfig)
                .ThenInclude(u => u.ArchiveConfig)
                    .ThenInclude(a => a!.AdditionalArchiveContents)
            .Include(u => u.UploadConfig)
                .ThenInclude(u => u.HosterAccountPool)
            .Include(u => u.HosterRegistration)
            .Where(u => u.ArchiveId == null && u.UploadState == UploadState.WaitingForArchive)
            .OrderBy(u => u.Id);
    }

    public async Task<Archive?> GetPossibleAssignableArchiveAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Include(a => a.ArchiveFiles)
            .Include(a => a.Uploads)
                .ThenInclude(u => u.UploadedFiles)
            .Include(a => a.ArchiveConfig)
                .ThenInclude(c => c.Release)
            .Include(a => a.ArchiveStorageFolder)
            .Where(a =>
                a.ArchiveConfigId == archiveConfigId && a.ArchiveState == ArchiveState.Created
            )
            .OrderByDescending(a => a.Id)
            .FirstOrDefaultAsync(cancellationToken: cancellationToken);
    }

    public async Task<bool> HasCompletedUploadForHosterAsync(
        int archiveConfigId,
        string hosterClassName,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite.Uploads.AnyAsync(
            u =>
                u.UploadConfig.ArchiveConfigId == archiveConfigId
                && u.HosterRegistration!.HosterClassName == hosterClassName
                && u.UploadState == UploadState.Completed,
            cancellationToken
        );
    }

    public async Task<bool> HasActiveUploadAsync(int archiveId, CancellationToken cancellationToken)
    {
        return await dbWrite.Uploads.AnyAsync(
            u =>
                u.ArchiveId == archiveId
                && (
                    u.UploadState == UploadState.Pending
                    || u.UploadState == UploadState.Uploading
                    || u.UploadState == UploadState.CancellationRequested
                ),
            cancellationToken
        );
    }

    public async Task<IReadOnlyList<int>> GetUsedArchiveFileSizesMbAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Where(a => a.ArchiveConfigId == archiveConfigId)
            .Select(a => a.ArchiveFileSizeMb)
            .Distinct()
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetKnownArchiveFileHashesAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    )
    {
        var archiveFileHashes = dbWrite
            .ArchiveFiles.Where(f =>
                f.Archive.ArchiveConfigId == archiveConfigId && f.Md5Hash != null
            )
            .Select(f => f.Md5Hash!);

        var uploadedFileHashes = dbWrite
            .UploadedFiles.Where(f =>
                f.ArchiveFile!.Archive.ArchiveConfigId == archiveConfigId && f.Md5Hash != null
            )
            .Select(f => f.Md5Hash!);

        return await archiveFileHashes
            .Union(uploadedFileHashes)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<bool> LastArchiveHasFilesWithoutHashAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Where(a => a.ArchiveConfigId == archiveConfigId && a.ArchiveFiles.Any())
            .OrderByDescending(a => a.Id)
            .Select(a => a.ArchiveFiles.Any(f => f.Md5Hash == null))
            .FirstOrDefaultAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<Archive>> GetInterruptedArchivesAsync(
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Include(a => a.ArchiveFiles)
            .Include(a => a.Uploads)
            .Include(a => a.ArchiveConfig)
                .ThenInclude(c => c.Release)
            .Where(a => a.ArchiveState == ArchiveState.Creating)
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<Archive>> GetCreationFailedArchivesWithWaitingUploadsAsync(
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Include(a =>
                a.Uploads.Where(u => u.UploadState == UploadState.WaitingForArchive)
            )
            .Where(a =>
                a.ArchiveState == ArchiveState.CreationFailed
                && a.Uploads.Any(u => u.UploadState == UploadState.WaitingForArchive)
            )
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public async Task<Archive> GetArchiveWithUploadsAsync(
        int archiveId,
        CancellationToken cancellationToken
    )
    {
        return await dbWrite
            .Archives.Include(a => a.Uploads)
            .SingleAsync(a => a.Id == archiveId, cancellationToken: cancellationToken);
    }

    public void Remove(Archive archive)
    {
        dbWrite.Remove(archive);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        return await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public void Add(Archive archive)
    {
        dbWrite.Add(archive);
    }
}
