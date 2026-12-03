namespace Bearcat.Website.Shared.BulkActions;

public sealed record ImageHosterAdditionSettings(
    int ImageHosterRegistrationId,
    string? Name,
    bool UploadCover,
    bool UploadScreenshots,
    bool UploadScreenshotGrid,
    bool RequeueAffectedEntries
);
