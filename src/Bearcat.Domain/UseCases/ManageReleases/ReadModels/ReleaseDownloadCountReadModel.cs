namespace Bearcat.Domain.UseCases.ManageReleases.ReadModels;

public record ReleaseDownloadCountReadModel(IReadOnlyList<UploadDownloadCountReadModel> Uploads)
{
    public long TotalDownloadCount => Uploads.Sum(upload => (long)upload.HighestFileDownloadCount);
}
