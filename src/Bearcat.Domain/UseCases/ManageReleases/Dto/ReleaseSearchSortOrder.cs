namespace Bearcat.Domain.UseCases.ManageReleases.Dto;

public enum ReleaseSearchSortOrder
{
    NameAscending = 1,
    CreatedAtDescending = 2,
    UploadsPostedAtDescending = 3,
    OfflineUploadConfigCountDescending = 4,
    DownloadCountDescending = 5,
}
