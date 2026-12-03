namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;

public sealed record CollectionImageHosterAdditionCandidate(
    int ReleaseCollectionId,
    bool IsAlreadyPresent
);
