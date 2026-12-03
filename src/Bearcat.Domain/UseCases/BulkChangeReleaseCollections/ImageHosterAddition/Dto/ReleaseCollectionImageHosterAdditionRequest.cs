using Bearcat.Domain.Entities;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Dto;

public sealed record ReleaseCollectionImageHosterAdditionRequest(
    int ImageHosterRegistrationId,
    string? Name,
    bool RequeueAffectedReleaseCollections
)
{
    public ImageUploadConfig CreateImageUploadConfig(int releaseCollectionId, string name)
    {
        return new ImageUploadConfig
        {
            ReleaseCollectionId = releaseCollectionId,
            Name = name,
            ImageHosterRegistrationId = ImageHosterRegistrationId,
            UploadCover = true,
            UploadScreenshots = false,
            UploadScreenshotGrid = false,
        };
    }
}
