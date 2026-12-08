using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageUploads.Repositories;

public interface IUploadFilesRepository
{
    Task<IReadOnlyList<Upload>> GetPendingUploadsAsync(
        IReadOnlySet<int> uploadIdsToExclude,
        CancellationToken cancellationToken
    );

    Task<IReadOnlySet<int>> GetReuploadIdsAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyDictionary<int, long>> GetReleaseDownloadCountByUploadIdAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyDictionary<int, DateTime?>> GetPrioritizedAtByUploadIdAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    );

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Upload>> GetOrphanedUploadsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<int>> GetCancellationRequestedUploadIdsAsync(
        CancellationToken cancellationToken
    );
    Task<bool> IsCancellationRequestedAsync(int uploadId, CancellationToken cancellationToken);
    Task<Upload?> GetUploadByIdAsync(int uploadId, CancellationToken cancellationToken);
    void ClearChangeTracker();

    Task<IReadOnlyDictionary<int, string>> GetConfigByHosterRegistrationId(
        CancellationToken cancellationToken
    );

    Task<IReadOnlyDictionary<string, HosterUploadConcurrencyInfo>> GetConfigByHosterClassName(
        CancellationToken cancellationToken
    );

    Task<HosterRegistration> GetHosterRegistrationByIdAsync(
        int hosterRegistrationId,
        CancellationToken cancellationToken
    );

    Task<bool> HasUnresolvedNotificationForUploadAsync(
        int uploadId,
        NotificationKind kind,
        CancellationToken cancellationToken
    );
}
