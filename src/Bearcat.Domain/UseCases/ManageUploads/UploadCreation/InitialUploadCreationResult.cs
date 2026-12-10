namespace Bearcat.Domain.UseCases.ManageUploads.UploadCreation;

public record InitialUploadCreationResult(
    int CreatedUploadCount,
    int BlockedByQualityGateReleaseCount
);
