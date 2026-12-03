namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;

public sealed record ReleaseImageHosterAdditionResult(
    int AddedImageUploadConfigCount,
    int RequeuedReleaseCount
);
