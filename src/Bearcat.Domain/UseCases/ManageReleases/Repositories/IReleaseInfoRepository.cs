using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;

namespace Bearcat.Domain.UseCases.ManageReleases.Repositories;

public interface IReleaseInfoRepository
{
    Task<
        IReadOnlyList<ActiveNfoDatabaseRegistrationReadModel>
    > GetActiveNfoDatabaseRegistrationsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Release>> GetReleasesWithoutInfoAsync(
        int count,
        DateTime lastCheckedThreshold,
        DateTime? afterCreatedAt,
        int afterReleaseId,
        CancellationToken cancellationToken = default
    );

    Task<bool> HasReleaseInfoAsync(int releaseId, CancellationToken cancellationToken = default);

    Task<Release> GetReleaseForMetadataUpdateAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    );

    Task<Release> GetReleaseWithInfoAsync(
        int releaseId,
        CancellationToken cancellationToken = default
    );

    void Remove(ReleaseInfo releaseInfo);

    void Remove(ReleaseMetadata metadata);

    void Remove(ReleaseNfo releaseNfo);

    void Remove(ImageUpload imageUpload);

    void DetachPendingReleaseInfo(Release release);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
