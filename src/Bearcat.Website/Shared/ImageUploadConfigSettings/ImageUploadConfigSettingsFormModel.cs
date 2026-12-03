namespace Bearcat.Website.Shared.ImageUploadConfigSettings;

public class ImageUploadConfigSettingsFormModel
{
    public string? Name { get; set; }

    public int? ImageHosterRegistrationId { get; set; }

    public bool UploadCover { get; set; } = true;

    public bool UploadScreenshots { get; set; }

    public bool UploadScreenshotGrid { get; set; }

    public bool HasUploadContent => UploadCover || UploadScreenshots || UploadScreenshotGrid;
}
