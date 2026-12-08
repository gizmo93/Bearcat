using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageReleases.Dto;

public record ReleaseSearchQuery(
    string? SearchTerm = null,
    ReleaseType? ReleaseType = null,
    ReleaseContentType? ReleaseContentType = null,
    string? PrimaryLanguageCode = null,
    OnlineState? OnlineState = null,
    int? HosterRegistrationId = null,
    string? ArchiverName = null,
    int? LinkCrypterRegistrationId = null,
    int? ReleaseGroupId = null,
    string? PostedLocationUrl = null,
    string? DownloadLink = null,
    string? ArchiveFileName = null,
    string? UploadId = null,
    bool? InPostQueue = null,
    ReleaseFailureKind? FailureKind = null,
    ReleaseSearchSortOrder SortOrder = ReleaseSearchSortOrder.NameAscending,
    int PageIndex = 0,
    int PageSize = 10
);
