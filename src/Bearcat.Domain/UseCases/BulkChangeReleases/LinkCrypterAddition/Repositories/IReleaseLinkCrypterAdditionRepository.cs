using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Repositories;

public interface IReleaseLinkCrypterAdditionRepository
{
    Task<IReadOnlyList<LinkCrypterAdditionCandidate>> GetUploadConfigCandidatesAsync(
        IReadOnlyList<int> releaseIds,
        ReleaseLinkCrypterAdditionRequest request,
        CancellationToken cancellationToken
    );

    Task AddLinkCryptersAsync(
        IReadOnlyList<UploadConfigLinkCrypter> uploadConfigLinkCrypters,
        CancellationToken cancellationToken
    );
}
