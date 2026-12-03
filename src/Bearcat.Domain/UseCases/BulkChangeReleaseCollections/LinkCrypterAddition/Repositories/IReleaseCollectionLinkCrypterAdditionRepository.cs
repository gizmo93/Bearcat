using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Repositories;

public interface IReleaseCollectionLinkCrypterAdditionRepository
{
    Task<IReadOnlyList<CollectionLinkCrypterAdditionCandidate>> GetUploadConfigCandidatesAsync(
        IReadOnlyList<int> releaseCollectionIds,
        int linkCrypterRegistrationId,
        string? hosterClassName,
        CancellationToken cancellationToken
    );

    Task AddLinkCryptersAsync(
        IReadOnlyList<UploadConfigLinkCrypter> uploadConfigLinkCrypters,
        CancellationToken cancellationToken
    );
}
