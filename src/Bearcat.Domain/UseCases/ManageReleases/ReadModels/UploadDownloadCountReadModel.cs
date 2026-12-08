namespace Bearcat.Domain.UseCases.ManageReleases.ReadModels;

public record UploadDownloadCountReadModel(
    int UploadId,
    string UploadTargetName,
    DateTime CreatedAt,
    int HighestFileDownloadCount
);
