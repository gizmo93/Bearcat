using Bearcat.Domain.Entities;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;

public sealed record ReleaseImageHosterAdditionRequest(
    int ImageHosterRegistrationId,
    string? Name,
    bool UploadCover,
    bool UploadScreenshots,
    bool UploadScreenshotGrid,
    bool RequeueAffectedReleases
)
{
    public ImageUploadConfig CreateImageUploadConfig(int releaseId, string name)
    {
        return new ImageUploadConfig
        {
            ReleaseId = releaseId,
            Name = name,
            ImageHosterRegistrationId = ImageHosterRegistrationId,
            UploadCover = UploadCover,
            UploadScreenshots = UploadScreenshots,
            UploadScreenshotGrid = UploadScreenshotGrid,
        };
    }
}
