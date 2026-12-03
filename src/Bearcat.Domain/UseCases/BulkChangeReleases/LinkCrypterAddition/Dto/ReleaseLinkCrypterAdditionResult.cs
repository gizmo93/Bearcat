namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;

public sealed record ReleaseLinkCrypterAdditionResult(
    int AddedUploadConfigLinkCrypterCount,
    int RequeuedReleaseCount
);
