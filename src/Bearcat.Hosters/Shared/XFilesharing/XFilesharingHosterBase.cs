using System.Globalization;
using System.Net;
using System.Text.Json;
using Bearcat.Abstractions;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.Hoster.Dto;
using Bearcat.Abstractions.Hoster.Exceptions;
using Bearcat.Abstractions.Hoster.Results;
using Bearcat.Abstractions.Transfers;
using Bearcat.Hosters.Extensions;
using Bearcat.Hosters.Shared.XFilesharing.Api;
using Microsoft.Extensions.Logging;
using FileInfoResult = Bearcat.Abstractions.Hoster.Results.FileInfoResult;

namespace Bearcat.Hosters.Shared.XFilesharing;

public abstract class XFilesharingHosterBase<TConfig>(
    IXFilesharingApiClient apiClient,
    ILogger logger
) : IHosterWithFolders, IHosterWithStorageQuota, IHosterWithFileInfo
    where TConfig : IXFilesharingHosterConfig
{
    private const string UnlimitedStorageLeftValue = "inf";

    private const int FileCodeLength = 12;

    public abstract string Name { get; }

    public abstract IReadOnlyList<string> FileLinkHostNames { get; }

    public abstract bool SupportsPremiumOnlyDownloads { get; }

    public IReadOnlyList<string> ConfigurationKeys => [nameof(IXFilesharingHosterConfig.ApiKey)];

    protected abstract string FileUrlFormat { get; }

    protected virtual int MaximumParallelUploads => 50;

    protected virtual int UploadRetryAttempts => 5;

    public TimeSpan UploadRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public async Task<UploadFileResult> UploadFileAsync(
        FileDto fileDto,
        IHosterConfig hosterConfig,
        ITransferProgress progress,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        var errors = new List<string>();

        foreach (var attempt in Enumerable.Range(start: 1, count: UploadRetryAttempts))
        {
            try
            {
                var response = await UploadFileInternalAsync(
                    fileDto: fileDto,
                    config: config,
                    progress: progress,
                    cancellationToken: cancellationToken
                );

                return new UploadFileResult(
                    IsSuccess: true,
                    ErrorMessages: [],
                    FileDto: fileDto,
                    FileUrl: BuildFileUrl(response.FileCode)
                );
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not HosterCredentialsRejectedException)
            {
                var message = ex.InnerException?.Message ?? ex.Message;

                logger.LogError(
                    ex,
                    message: "Upload attempt {Attempt} failed for file {FileName}: {Message}",
                    attempt,
                    fileDto.FullFileName,
                    message
                );

                errors.Add(message);
            }

            if (attempt < UploadRetryAttempts)
            {
                await Task.Delay(UploadRetryDelay, cancellationToken);
            }
        }

        return new UploadFileResult(
            IsSuccess: false,
            FileDto: fileDto,
            ErrorMessages: errors,
            FileUrl: null
        );
    }

    public async Task<FileExistResult> CheckFilesExistAsync(
        IHosterConfig hosterConfig,
        IReadOnlyList<FileUrlToCheckDto> files,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();
        var fileUrls = files.Select(file => file.Url).ToList();

        var fileUrlByFileCode = fileUrls
            .Distinct()
            .Select(url => new { Url = url, FileCode = ExtractFileCode(url) })
            .Where(file => !string.IsNullOrWhiteSpace(file.FileCode))
            .GroupBy(file => file.FileCode!)
            .ToDictionary(group => group.Key, group => group.First().Url);

        try
        {
            var results = await apiClient.FilesExistAsync(
                apiKey: config.ApiKey,
                fileCodes: fileUrlByFileCode.Keys.ToHashSet(),
                cancellationToken: cancellationToken
            );

            var matchedResults = results
                .Where(kvp => fileUrlByFileCode.ContainsKey(kvp.Key))
                .ToList();

            var statusPerFileUrl = matchedResults.ToDictionary(
                kvp => fileUrlByFileCode[kvp.Key],
                kvp => kvp.Value.Exists
            );

            var downloadCountPerFileUrl = matchedResults
                .Where(kvp => kvp.Value.DownloadCount is not null)
                .ToDictionary(
                    kvp => fileUrlByFileCode[kvp.Key],
                    kvp => kvp.Value.DownloadCount!.Value
                );

            return new FileExistResult(
                IsSuccess: true,
                ErrorMessages: [],
                StatusPerFileUrl: statusPerFileUrl,
                DownloadCountPerFileUrl: downloadCountPerFileUrl
            );
        }
        catch (Exception ex) when (ex is not HosterCredentialsRejectedException)
        {
            return new FileExistResult(
                IsSuccess: false,
                ErrorMessages: [ex.InnerException?.Message ?? ex.Message],
                StatusPerFileUrl: new Dictionary<string, bool>()
            );
        }
    }

    public async Task<FileInfoResult> GetFileInfosAsync(
        IHosterConfig hosterConfig,
        IReadOnlyList<string> fileLinks,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        var fileCodePerFileLink = FileInfoResultMapping.GetFileIdPerFileLink(fileLinks, fileLink =>
            ConvertToOwnFileLinkFormat(fileLink) is { } ownFileLink
                ? ExtractFileCode(ownFileLink)
                : null
        );

        try
        {
            var fileInfoPerFileCode = await apiClient.GetFileInfosAsync(
                apiKey: config.ApiKey,
                fileCodes: fileCodePerFileLink.Values.ToHashSet(),
                cancellationToken: cancellationToken
            );

            return FileInfoResultMapping.CreateResult(fileCodePerFileLink, fileInfoPerFileCode);
        }
        catch (Exception ex)
            when (ex is not (OperationCanceledException or HosterCredentialsRejectedException))
        {
            return FileInfoResultMapping.CreateFailedResult(ex);
        }
    }

    public string? ConvertToOwnFileLinkFormat(string fileLink)
    {
        var fileLinkUri = FileLinkHostMatching.ParseFileLinkWithAnyHostName(
            fileLink,
            FileLinkHostNames
        );

        var firstPathSegment = fileLinkUri is null
            ? null
            : FileLinkHostMatching.GetPathSegments(fileLinkUri).FirstOrDefault();

        if (firstPathSegment is null)
        {
            return null;
        }

        var fileCode = firstPathSegment.Replace(
            ".html",
            string.Empty,
            StringComparison.OrdinalIgnoreCase
        );

        return fileCode.Length == FileCodeLength && fileCode.All(char.IsAsciiLetterOrDigit)
            ? BuildFileUrl(fileCode)
            : null;
    }

    public async Task<DownloadFileResult> DownloadFileAsync(
        DownloadFileDto file,
        string targetFilePath,
        IHosterConfig hosterConfig,
        ITransferProgress progress,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        try
        {
            var fileCode = ExtractFileCode(file.HosterFileLink)
                ?? throw new InvalidOperationException(
                    $"Could not extract file code from URL {file.HosterFileLink}"
                );

            await apiClient.DownloadFileAsync(
                apiKey: config.ApiKey,
                fileCode: fileCode,
                targetFilePath: targetFilePath,
                progress: progress,
                expectedSizeBytes: file.ExpectedSizeBytes,
                cancellationToken: cancellationToken
            );

            return new DownloadFileResult(IsSuccess: true, ErrorMessages: []);
        }
        catch (Exception ex)
            when (ex is not (OperationCanceledException or HosterCredentialsRejectedException))
        {
            logger.LogError(
                ex,
                "Failed to download file {FileLink} from {HosterName}: {Message}",
                file.HosterFileLink,
                Name,
                ex.InnerException?.Message ?? ex.Message
            );

            return DownloadFailure.FromException(ex);
        }
    }

    public async Task<IReadOnlyDictionary<string, long>> GetFileSizesAsync(
        IReadOnlyList<string> fileUrls,
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        var fileUrlByFileCode = fileUrls
            .Distinct()
            .Select(url => new { Url = url, FileCode = ExtractFileCode(url) })
            .Where(file => !string.IsNullOrWhiteSpace(file.FileCode))
            .GroupBy(file => file.FileCode!)
            .ToDictionary(group => group.Key, group => group.First().Url);

        try
        {
            var sizes = await apiClient.GetFileSizesAsync(
                apiKey: config.ApiKey,
                fileCodes: fileUrlByFileCode.Keys.ToHashSet(),
                cancellationToken: cancellationToken
            );

            return sizes
                .Where(kvp => fileUrlByFileCode.ContainsKey(kvp.Key))
                .ToDictionary(kvp => fileUrlByFileCode[kvp.Key], kvp => kvp.Value);
        }
        catch (Exception ex)
            when (ex is not (OperationCanceledException or HosterCredentialsRejectedException))
        {
            logger.LogError(
                ex,
                "Failed to look up file sizes on {HosterName}: {Message}",
                Name,
                ex.InnerException?.Message ?? ex.Message
            );

            return new Dictionary<string, long>();
        }
    }

    public IHosterConfig DeserializeHosterConfig(string serializedConfig)
    {
        var config = JsonSerializer.Deserialize<TConfig>(serializedConfig);

        return config
            ?? throw new InvalidOperationException(
                $"Failed to deserialize {typeof(TConfig).Name} config"
            );
    }

    public string SerializeHosterConfig(Dictionary<string, string> hosterConfig)
    {
        return JsonSerializer.Serialize(hosterConfig);
    }

    public bool HasFixedParallelUploadLimit => false;

    public int? DefaultMaximumParallelUploads => MaximumParallelUploads;

    public Task<int?> GetMaximumParallelUploadsAsync(
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        return Task.FromResult(DefaultMaximumParallelUploads);
    }

    public async Task<TryLoginResult> TryLoginAsync(
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        try
        {
            var result = await apiClient.GetAccountInfoAsync(
                apiKey: config.ApiKey,
                cancellationToken: cancellationToken
            );

            var isSuccess = result.Status is (int)HttpStatusCode.OK;

            return new TryLoginResult(
                IsSuccess: isSuccess,
                ErrorMessage: isSuccess ? null : result.Msg
            );
        }
        catch (Exception ex)
        {
            return new TryLoginResult(
                IsSuccess: false,
                ErrorMessage: ex.InnerException?.Message ?? ex.Message
            );
        }
    }

    public async Task<HosterStorageQuota> GetStorageQuotaAsync(
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        var response = await apiClient.GetAccountInfoAsync(
            apiKey: config.ApiKey,
            cancellationToken: cancellationToken
        );

        if (response.Status != (int)HttpStatusCode.OK)
        {
            XFilesharingApiKeyRejection.ThrowIfRejected(response.Status, response.Msg);

            throw new InvalidOperationException(
                $"{Name} account info request failed: {response.Msg}"
            );
        }

        var storageLeft = response.Result!.StorageLeft;

        if (storageLeft == UnlimitedStorageLeftValue)
        {
            return HosterStorageQuota.Unlimited();
        }

        var freeBytes = long.Parse(storageLeft, CultureInfo.InvariantCulture);
        long? totalBytes = response.Result.StorageUsed is { } storageUsed
            ? freeBytes + long.Parse(storageUsed, CultureInfo.InvariantCulture)
            : null;

        return HosterStorageQuota.Limited(freeBytes: freeBytes, totalBytes: totalBytes);
    }

    public async Task<string> CreateFolderAsync(
        string folderName,
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        return await apiClient.CreateFolderAsync(
            apiKey: config.ApiKey,
            folderName: folderName,
            cancellationToken: cancellationToken
        );
    }

    public async Task<IReadOnlyList<HosterFolderContentStateDto>> GetFolderContentStatesAsync(
        IReadOnlyList<string> folderIds,
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();
        var folderContentStates = new List<HosterFolderContentStateDto>();

        foreach (var folderId in folderIds)
        {
            try
            {
                var folderContentState = await apiClient.GetFolderContentStateAsync(
                    apiKey: config.ApiKey,
                    folderId: folderId,
                    cancellationToken: cancellationToken
                );

                folderContentStates.Add(
                    new HosterFolderContentStateDto(folderId, folderContentState)
                );
            }
            catch (Exception ex)
                when (ex is not HosterCredentialsRejectedException
                    && !cancellationToken.IsCancellationRequested
                )
            {
                logger.LogWarning(
                    ex,
                    "Failed to get the content state of folder {FolderId} on {HosterName}",
                    folderId,
                    Name
                );
            }
        }

        return folderContentStates;
    }

    public async Task DeleteFolderAsync(
        string folderId,
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();

        await apiClient.DeleteFolderAsync(
            apiKey: config.ApiKey,
            folderId: folderId,
            cancellationToken: cancellationToken
        );
    }

    public async Task MoveFileToFolderAsync(
        string fileUrl,
        string? externalId,
        string folderId,
        IHosterConfig hosterConfig,
        CancellationToken cancellationToken
    )
    {
        var config = hosterConfig.As<TConfig>();
        var fileCode = ExtractFileCode(fileUrl);

        if (string.IsNullOrWhiteSpace(fileCode))
        {
            throw new InvalidOperationException($"Could not extract file code from URL {fileUrl}");
        }

        await apiClient.SetFileFolderAsync(
            apiKey: config.ApiKey,
            fileCode: fileCode,
            folderId: folderId,
            cancellationToken: cancellationToken
        );
    }

    protected virtual string BuildFileUrl(string fileCode)
    {
        return string.Format(CultureInfo.InvariantCulture, FileUrlFormat, fileCode);
    }

    protected virtual string? ExtractFileCode(string fileUrl)
    {
        var fileCode = fileUrl;

        if (Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri))
        {
            fileCode = uri.AbsolutePath;
        }

        fileCode = fileCode.Trim('/').Split('/').LastOrDefault() ?? string.Empty;

        if (fileCode.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            fileCode = fileCode[..^".html".Length];
        }

        return string.IsNullOrWhiteSpace(fileCode) ? null : fileCode;
    }

    private async Task<UploadFileResponse> UploadFileInternalAsync(
        FileDto fileDto,
        TConfig config,
        ITransferProgress progress,
        CancellationToken cancellationToken
    )
    {
        var uploadRequest = await apiClient.RequestUploadAsync(
            apiKey: config.ApiKey,
            cancellationToken: cancellationToken
        );

        if (!((HttpStatusCode)uploadRequest.Status).IsSuccessStatusCode)
        {
            XFilesharingApiKeyRejection.ThrowIfRejected(uploadRequest.Status, uploadRequest.Msg);

            throw new InvalidOperationException(uploadRequest.Msg);
        }

        if (
            string.IsNullOrWhiteSpace(uploadRequest.UploadUrl)
            || string.IsNullOrWhiteSpace(uploadRequest.SessionId)
        )
        {
            throw new InvalidOperationException("Upload server response is missing upload data");
        }

        await using var stream = SequentialFileReader.OpenRead(fileDto.FullFileName);

        var uploadResponse = await apiClient.UploadFileAsync(
            stream: new ThrottledProgressReportingStream(stream, progress, stream.Length),
            uploadUrl: uploadRequest.UploadUrl,
            sessionId: uploadRequest.SessionId,
            fileName: Path.GetFileName(fileDto.FullFileName),
            cancellationToken: cancellationToken
        );

        if (string.IsNullOrWhiteSpace(uploadResponse.FileCode))
        {
            throw new InvalidOperationException("Upload response is missing file code");
        }

        if (!string.IsNullOrWhiteSpace(fileDto.FolderId))
        {
            await MoveUploadedFileToFolderAsync(
                fileDto: fileDto,
                fileCode: uploadResponse.FileCode,
                folderId: fileDto.FolderId,
                config: config,
                cancellationToken: cancellationToken
            );
        }

        if (fileDto.PremiumOnlyDownload)
        {
            await apiClient.SetFilePropertiesAsync(
                apiKey: config.ApiKey,
                fileCode: uploadResponse.FileCode,
                premiumOnly: true,
                cancellationToken: cancellationToken
            );
        }

        return uploadResponse;
    }

    private async Task MoveUploadedFileToFolderAsync(
        FileDto fileDto,
        string fileCode,
        string folderId,
        TConfig config,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await apiClient.SetFileFolderAsync(
                apiKey: config.ApiKey,
                fileCode: fileCode,
                folderId: folderId,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex)
            when (ex is not (OperationCanceledException or HosterCredentialsRejectedException))
        {
            var fileStatusPerFileCode = await apiClient.FilesExistAsync(
                apiKey: config.ApiKey,
                fileCodes: new HashSet<string> { fileCode },
                cancellationToken: cancellationToken
            );

            if (
                !fileStatusPerFileCode.TryGetValue(fileCode, out var fileStatus)
                || !fileStatus.Exists
            )
            {
                logger.LogError(
                    ex,
                    "{HosterName} returned file code {FileCode} for file {FileName}, but the file does not exist after moving it to folder {FolderId} failed",
                    Name,
                    fileCode,
                    fileDto.FullFileName,
                    folderId
                );

                throw new InvalidOperationException(
                    $"The hoster returned file code {fileCode} for the upload, but the file does not exist on the hoster ({ex.Message})"
                );
            }

            logger.LogWarning(
                ex,
                "Could not move file {FileName} with file code {FileCode} to folder {FolderId} on {HosterName}. The file exists, so the upload is kept",
                fileDto.FullFileName,
                fileCode,
                folderId,
                Name
            );
        }
    }
}
