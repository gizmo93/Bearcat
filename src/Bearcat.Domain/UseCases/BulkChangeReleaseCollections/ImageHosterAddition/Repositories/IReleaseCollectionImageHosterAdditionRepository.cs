using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Repositories;

public interface IReleaseCollectionImageHosterAdditionRepository
{
    Task<IReadOnlyList<CollectionImageHosterAdditionCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        int imageHosterRegistrationId,
        CancellationToken cancellationToken
    );

    Task AddImageUploadConfigsAsync(
        IReadOnlyList<ImageUploadConfig> imageUploadConfigs,
        CancellationToken cancellationToken
    );
}
