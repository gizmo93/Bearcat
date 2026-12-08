using Bearcat.Domain.ValueObjects;

namespace Bearcat.Api.Contracts.Releases;

public record ReleaseSearchRequest
{
    /// <summary>
    /// Case-insensitive substring match on the release name and the release folder path.
    /// </summary>
    public string? SearchTerm { get; init; }

    public ReleaseType? ReleaseType { get; init; }

    public ReleaseContentType? ReleaseContentType { get; init; }

    public string? PrimaryLanguageCode { get; init; }

    public OnlineState? OnlineState { get; init; }

    /// <summary>
    /// Only releases with an upload config that targets this hoster account, or an account pool that contains it.
    /// </summary>
    public int? HosterRegistrationId { get; init; }

    public string? ArchiverName { get; init; }

    public int? LinkCrypterRegistrationId { get; init; }

    public int? ReleaseGroupId { get; init; }

    /// <summary>
    /// Only return releases posted to a location whose url contains this value.
    /// For example "https://www.my-forum.com" will list all releases that were posted to that forum.
    /// </summary>
    public string? PostedLocationUrl { get; init; }

    /// <summary>
    /// Only return releases that have an uploaded file with this hoster link.
    /// A full link starting with "http://" or "https://" must match exactly.
    /// Any other value matches every hoster link that contains it, ignoring case.
    /// </summary>
    public string? DownloadLink { get; init; }

    /// <summary>
    /// Only return releases that have an archive file whose name contains this value.
    /// </summary>
    public string? ArchiveFileName { get; init; }

    /// <summary>
    /// Only return the release of this upload id
    /// </summary>
    public string? UploadId { get; init; }

    /// <summary>
    /// true returns releases the post queue would show (all active uploads completed, release link crypter containers and image uploads present, and not posted since the latest completed upload). false returns all other releases.
    /// </summary>
    public bool? InPostQueue { get; init; }

    /// <summary>
    /// ImageUploadFailed returns releases with a failed image upload. LinkCrypterContainerFailed returns releases with a release link crypter container whose creation or update failed.
    /// </summary>
    public ReleaseFailureKind? FailureKind { get; init; }

    public int PageIndex { get; init; }

    public int PageSize { get; init; } = 10;
}
