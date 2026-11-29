namespace Bearcat.Domain.UseCases.ManageUploads.ReadModels;

public record UploadedFileErrorGroup(
    int UploadId,
    IReadOnlyList<string> ErrorMessages,
    int FileCount
);
