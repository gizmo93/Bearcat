using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Repositories;

public interface IReleaseImageHosterAdditionRepository
{
    Task<IReadOnlyList<ImageHosterAdditionCandidate>> GetCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        int imageHosterRegistrationId,
        CancellationToken cancellationToken
    );

    Task AddImageUploadConfigsAsync(
        IReadOnlyList<ImageUploadConfig> imageUploadConfigs,
        CancellationToken cancellationToken
    );
}
