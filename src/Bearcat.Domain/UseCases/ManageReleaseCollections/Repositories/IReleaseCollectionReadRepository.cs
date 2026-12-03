using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;

namespace Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;

public interface IReleaseCollectionReadRepository
{
    Task<PagedResult<ReleaseCollectionReadModel>> SearchAsync(
        ReleaseCollectionSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<int>> GetReleaseCollectionIdsOfSearchAsync(
        ReleaseCollectionSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<ReleaseOnlineStateCounts> CountByOnlineStateAsync(
        ReleaseCollectionSearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<ReleaseCollectionDetailReadModel?> GetDetailAsync(
        int releaseCollectionId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<CollectionPostQueueItemReadModel>> GetPostQueueAsync(
        CancellationToken cancellationToken = default
    );

    Task<int> CountPostQueueAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CollectionArchiveConfigOptionReadModel>> GetArchiveConfigOptionsAsync(
        int releaseCollectionId,
        CancellationToken cancellationToken = default
    );

    Task<
        IReadOnlyList<ReleaseExternalIdentifierReadModel>
    > GetManualMediaDatabaseIdentifiersOfReleasesAsync(
        int releaseCollectionId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<CollectionImageUploadReadModel>> GetImageUploadsAsync(
        int releaseCollectionId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<AvailableReleaseReadModel>> SearchAvailableReleasesAsync(
        int releaseCollectionId,
        string? searchTerm,
        CancellationToken cancellationToken = default
    );
}
