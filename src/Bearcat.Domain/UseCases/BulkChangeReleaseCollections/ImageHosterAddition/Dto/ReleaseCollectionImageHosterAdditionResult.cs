namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Dto;

public sealed record ReleaseCollectionImageHosterAdditionResult(
    int AddedImageUploadConfigCount,
    int RequeuedReleaseCollectionCount
);
