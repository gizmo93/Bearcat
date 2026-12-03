namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Dto;

public sealed record ReleaseCollectionLinkCrypterAdditionResult(
    int ExtendedUploadSlotCount,
    int RequeuedReleaseCollectionCount
);
