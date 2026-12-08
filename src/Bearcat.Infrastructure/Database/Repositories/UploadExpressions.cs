using System.Linq.Expressions;
using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Infrastructure.Database.Repositories;

internal static class UploadExpressions
{
    private static readonly List<UploadState> ReuploadBlockingStates =
    [
        UploadState.Pending,
        UploadState.Uploading,
        UploadState.WaitingForArchive,
        UploadState.CancellationRequested,
    ];

    public static readonly Expression<Func<Upload, bool>> UploadCanBeManuallyReuploaded = upload =>
        (
            upload.UploadState == UploadState.Canceled
            || upload.UploadState == UploadState.Failed
            || upload.OnlineState == OnlineState.Offline
            || upload.OnlineState == OnlineState.PartiallyOnline
        )
        && !upload.UploadConfig.Uploads.Any(otherUpload =>
            otherUpload.Id != upload.Id
            && (
                otherUpload.OnlineState == OnlineState.Online
                || ReuploadBlockingStates.Contains(otherUpload.UploadState)
                || (otherUpload.Id > upload.Id && otherUpload.UploadState == UploadState.Failed)
            )
        );

    public static Expression<Func<Upload, bool>> UploadIsReupload(IBearcatReadDbContext dbRead)
    {
        return upload =>
            dbRead.Uploads.Any(otherUpload =>
                otherUpload.UploadConfig.ReleaseId == upload.UploadConfig.ReleaseId
                && otherUpload.UploadedAt != null
                && otherUpload.UploadedAt < upload.CreatedAt
            );
    }

    public static Expression<Func<Upload, long>> BuildReleaseDownloadCount(
        IBearcatReadDbContext dbRead
    )
    {
        return upload =>
            dbRead
                .Uploads.Where(releaseUpload =>
                    releaseUpload.UploadConfig.ReleaseId == upload.UploadConfig.ReleaseId
                )
                .Sum(releaseUpload =>
                    (long?)
                        releaseUpload.UploadedFiles.Max(uploadedFile => uploadedFile.DownloadCount)
                    ?? 0
                );
    }
}
