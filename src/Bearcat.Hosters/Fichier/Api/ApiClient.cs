using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.Hoster.Dto;
using Bearcat.Abstractions.Hoster.Exceptions;
using Bearcat.Abstractions.Hoster.Results;
using Bearcat.Abstractions.Transfers;
using Bearcat.Hosters.Fichier.Api.Download;
using Bearcat.Hosters.Fichier.Api.File;
using Bearcat.Hosters.Fichier.Api.Folder;
using Bearcat.Hosters.Fichier.Api.Upload;
using Bearcat.Hosters.Fichier.Api.User;
using Bearcat.Hosters.Shared;
using Microsoft.Extensions.Logging;
using Refit;

namespace Bearcat.Hosters.Fichier.Api;

public class ApiClient(
    IFichierApi api,
    HttpClientProvider httpClientProvider,
    HosterFileDownloader fileDownloader,
    ILogger<ApiClient> logger
) : IFichierApiClient
{
    public const string ApiBaseUrl = "https://api.1fichier.com/v1";

    public const string UploadHttpClientName = "FichierUploadHttpClient";

    public const string CheckLinksHttpClientName = "FichierCheckLinksHttpClient";

    private const string CheckLinksUrl = "https://1fichier.com/check_links.pl";

    private const int MaxLinksPerCheckLinksRequest = 100;

    private const int MaxDownloadTokenAttempts = 5;

    private const int RootFolderId = 0;

    private const string FolderNotFoundMessage = "Folder not found";

    private const string AccountLockedMessage = "Account locked";

    private const int MaxListedFolders = 5000;

    private static readonly JsonSerializerOptions JsonSerializerOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        PropertyNameCaseInsensitive = true,
    };

    private readonly Dictionary<string, RootFolderList> rootFolderListPerApiKey = new(
        StringComparer.Ordinal
    );

    public TimeSpan RateLimitRetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan FolderListRequestDelay { get; init; } = TimeSpan.FromMilliseconds(400);

    public async Task<EndUploadResponse> UploadFileAsync(
        FichierConfig config,
        Stream stream,
        string fileName,
        string? folderId,
        CancellationToken cancellationToken
    )
    {
        var uploadServer = await GetUploadServerAsync(config, cancellationToken);

        if (!IsValidUploadId(uploadServer.Id) || string.IsNullOrWhiteSpace(uploadServer.Url))
        {
            throw new HttpRequestException("1fichier did not return a valid upload server");
        }

        await UploadToServerAsync(
            config,
            uploadServer,
            stream,
            fileName,
            folderId,
            cancellationToken
        );

        var endUploadResponse = await EndUploadAsync(uploadServer, cancellationToken);

        if (endUploadResponse.Links.Count == 0)
        {
            throw new HttpRequestException(
                endUploadResponse.Message
                    ?? endUploadResponse.Status
                    ?? $"1fichier did not return a download link. Response: {endUploadResponse.RawContent}"
            );
        }

        return endUploadResponse;
    }

    public async Task<string> CreateFolderAsync(
        FichierConfig config,
        string folderName,
        CancellationToken cancellationToken
    )
    {
        var authorization = GetAuthorizationHeader(config.ApiKey);
        var rootFolder = await SendApiRequestAsync(() =>
            api.GetFolderListAsync(
                authorization,
                new FolderListRequest { FolderId = RootFolderId },
                cancellationToken
            )
        );

        EnsureOk(rootFolder.Status, rootFolder.Message, "1fichier folder list failed");

        var existingFolder = rootFolder.SubFolders.FirstOrDefault(folder =>
            string.Equals(folder.Name, folderName, StringComparison.Ordinal)
            && folder.Id is not null
        );

        if (existingFolder is not null)
        {
            return existingFolder.Id!.Value.ToString(CultureInfo.InvariantCulture);
        }

        var createdFolder = await SendApiRequestAsync(() =>
            api.CreateFolderAsync(
                authorization,
                new CreateFolderRequest { Name = folderName, FolderId = RootFolderId },
                cancellationToken
            )
        );

        EnsureOk(createdFolder.Status, createdFolder.Message, "1fichier folder creation failed");

        return createdFolder.FolderId?.ToString(CultureInfo.InvariantCulture)
            ?? throw new HttpRequestException("1fichier folder creation returned no folder id");
    }

    public async Task<IReadOnlyList<HosterFolderContentStateDto>> GetFolderContentStatesAsync(
        FichierConfig config,
        IReadOnlyList<string> folderIds,
        CancellationToken cancellationToken
    )
    {
        var authorization = GetAuthorizationHeader(config.ApiKey);
        var rootFolderList = await GetRootFolderListAsync(config.ApiKey, cancellationToken);
        var folderContentStates = new List<HosterFolderContentStateDto>();

        foreach (var folderId in folderIds)
        {
            if (!rootFolderList.FolderIds.Contains(folderId))
            {
                if (rootFolderList.IsComplete)
                {
                    folderContentStates.Add(
                        new HosterFolderContentStateDto(folderId, HosterFolderContentState.NotFound)
                    );
                }

                continue;
            }

            await Task.Delay(FolderListRequestDelay, cancellationToken);

            try
            {
                var folder = await SendApiRequestAsync(() =>
                    api.GetFolderListAsync(
                        authorization: authorization,
                        request: new FolderListRequest
                        {
                            FolderId = int.Parse(folderId, CultureInfo.InvariantCulture),
                        },
                        cancellationToken: cancellationToken
                    )
                );

                EnsureOk(folder.Status, folder.Message, "1fichier folder list failed");

                var folderContentState =
                    folder.Files == 0 && folder.SubFolders.Count == 0
                        ? HosterFolderContentState.Empty
                        : HosterFolderContentState.NotEmpty;

                folderContentStates.Add(
                    new HosterFolderContentStateDto(folderId, folderContentState)
                );
            }
            catch (ApiException exception)
                when (exception.StatusCode == HttpStatusCode.NotFound
                    && TryDeserializeErrorResponse(exception.Content)
                        ?.Message?.StartsWith(FolderNotFoundMessage, StringComparison.Ordinal)
                        == true
                )
            {
                folderContentStates.Add(
                    new HosterFolderContentStateDto(folderId, HosterFolderContentState.NotFound)
                );
            }
            catch (ApiException exception)
                when (exception.StatusCode
                        is HttpStatusCode.Forbidden
                            or HttpStatusCode.TooManyRequests
                )
            {
                throw new HttpRequestException(
                    $"1fichier blocked the folder list of folder {folderId} with status code {(int)exception.StatusCode}, stopping to avoid a ban: {exception.Content}",
                    exception,
                    exception.StatusCode
                );
            }
            catch (Exception ex)
                when (ex is not HosterCredentialsRejectedException
                    && !cancellationToken.IsCancellationRequested
                )
            {
                logger.LogWarning(
                    ex,
                    "Failed to get the content state of folder {FolderId} on 1fichier: {ErrorContent}",
                    folderId,
                    (ex as ApiException)?.Content
                );
            }
        }

        return folderContentStates;
    }

    public async Task DeleteFolderAsync(
        FichierConfig config,
        string folderId,
        CancellationToken cancellationToken
    )
    {
        var response = await api.DeleteFolderAsync(
            authorization: GetAuthorizationHeader(config.ApiKey),
            request: new DeleteFolderRequest
            {
                FolderId = int.Parse(folderId, CultureInfo.InvariantCulture),
            },
            cancellationToken: cancellationToken
        );

        if (
            response.IsSuccessStatusCode
            && string.Equals(response.Content?.Status, "OK", StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        var errorContent = (response.Error as ApiException)?.Content;
        var message = response.Content?.Message
            ?? TryDeserializeErrorResponse(errorContent)?.Message;

        if (
            response.StatusCode == HttpStatusCode.NotFound
            && message is not null
            && message.StartsWith(FolderNotFoundMessage, StringComparison.Ordinal)
        )
        {
            return;
        }

        ThrowIfApiKeyRejected(response.StatusCode, errorContent);

        throw new HttpRequestException(
            message ?? $"1fichier folder deletion failed with status code {response.StatusCode}",
            inner: null,
            statusCode: response.StatusCode
        );
    }

    public async Task MoveFileToFolderAsync(
        FichierConfig config,
        string fileUrl,
        string folderId,
        CancellationToken cancellationToken
    )
    {
        var response = await SendApiRequestAsync(() =>
            api.MoveFilesAsync(
                GetAuthorizationHeader(config.ApiKey),
                new MoveFileRequest
                {
                    Urls = [fileUrl],
                    DestinationFolderId = ParseFolderId(folderId),
                },
                cancellationToken
            )
        );

        EnsureOk(response.Status, response.Message, "1fichier file move failed");
    }

    public async Task<IReadOnlyDictionary<string, bool>> CheckLinksAsync(
        FichierConfig config,
        IReadOnlyList<string> fileUrls,
        CancellationToken cancellationToken
    )
    {
        var linkStatesByFileUrl = await GetLinkStatesByFileUrlAsync(fileUrls, cancellationToken);

        return linkStatesByFileUrl.ToDictionary(pair => pair.Key, pair => pair.Value.IsOnline);
    }

    public async Task<IReadOnlyDictionary<string, HostedFileInfo>> GetFileInfosAsync(
        FichierConfig config,
        IReadOnlyList<string> fileUrls,
        CancellationToken cancellationToken
    )
    {
        var linkStatesByFileUrl = await GetLinkStatesByFileUrlAsync(fileUrls, cancellationToken);

        return linkStatesByFileUrl.ToDictionary(
            pair => pair.Key,
            pair => new HostedFileInfo(
                IsOnline: pair.Value.IsOnline,
                FileName: pair.Value.FileName,
                SizeBytes: pair.Value.SizeBytes
            )
        );
    }

    public async Task<IReadOnlyDictionary<string, long>> GetFileSizesAsync(
        FichierConfig config,
        IReadOnlyList<string> fileUrls,
        CancellationToken cancellationToken
    )
    {
        var linkStatesByFileUrl = await GetLinkStatesByFileUrlAsync(fileUrls, cancellationToken);

        return linkStatesByFileUrl
            .Where(pair => pair.Value.SizeBytes is > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value.SizeBytes!.Value);
    }

    public async Task<UserInfoResponse> GetUserInfoAsync(
        FichierConfig config,
        CancellationToken cancellationToken
    )
    {
        var response = await api.GetUserInfoAsync(
            GetAuthorizationHeader(config.ApiKey),
            new UserInfoRequest(),
            cancellationToken
        );

        if (!response.IsSuccessStatusCode || response.Content is null)
        {
            var errorContent = (response.Error as ApiException)?.Content;

            ThrowIfApiKeyRejected(response.StatusCode, errorContent);

            throw new HttpRequestException(
                response.Content?.Message
                    ?? TryDeserializeErrorResponse(errorContent)?.Message
                    ?? $"1fichier user info request failed with status code {response.StatusCode}",
                inner: null,
                statusCode: response.StatusCode
            );
        }

        return response.Content;
    }

    public async Task DownloadFileAsync(
        FichierConfig config,
        string fileUrl,
        string targetFilePath,
        ITransferProgress progress,
        long? expectedSizeBytes,
        CancellationToken cancellationToken
    )
    {
        var downloadUrl = await GetDownloadUrlAsync(config, fileUrl, cancellationToken);

        await fileDownloader.DownloadToFileAsync(
            downloadUrl: downloadUrl,
            targetFilePath: targetFilePath,
            progress: progress,
            expectedSizeBytes: expectedSizeBytes,
            cancellationToken: cancellationToken
        );
    }

    private async Task<string> GetDownloadUrlAsync(
        FichierConfig config,
        string fileUrl,
        CancellationToken cancellationToken
    )
    {
        foreach (var attempt in Enumerable.Range(1, MaxDownloadTokenAttempts))
        {
            try
            {
                var response = await api.GetDownloadTokenAsync(
                    GetAuthorizationHeader(config.ApiKey),
                    new DownloadTokenRequest { Url = fileUrl },
                    cancellationToken
                );

                if (response.IsSuccessStatusCode)
                {
                    return ReadDownloadUrl(response.Content, fileUrl);
                }

                if (response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    var errorContent = response.Error is ApiException apiException
                        ? apiException.Content
                        : response.Error?.Message;

                    ThrowIfApiKeyRejected(response.StatusCode, errorContent);

                    throw new HttpRequestException(
                        $"1fichier download token request for {fileUrl} failed with status code {response.StatusCode}: {errorContent}"
                    );
                }

                logger.LogInformation(
                    "Rate limited by 1fichier API while requesting a download token for {FileUrl}, waiting before retrying (Attempt {Attempt})",
                    fileUrl,
                    attempt
                );
            }
            catch (ApiException exception)
                when (exception.StatusCode == HttpStatusCode.TooManyRequests)
            {
                logger.LogInformation(
                    exception,
                    "Rate limited by 1fichier API while requesting a download token for {FileUrl}, waiting before retrying (Attempt {Attempt})",
                    fileUrl,
                    attempt
                );
            }

            await Task.Delay(RateLimitRetryDelay, cancellationToken);
        }

        throw new HttpRequestException(
            $"1fichier kept rate limiting the download token request for {fileUrl}"
        );
    }

    private static string ReadDownloadUrl(DownloadTokenResponse? response, string fileUrl)
    {
        if (
            response is null
            || !string.Equals(response.Status, "OK", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(response.Url)
        )
        {
            throw new HttpRequestException(
                $"1fichier did not return a download URL for {fileUrl}: {response?.Message ?? response?.Status ?? "unknown error"}"
            );
        }

        return response.Url;
    }

    private async Task UploadToServerAsync(
        FichierConfig config,
        GetUploadServerResponse uploadServer,
        Stream stream,
        string fileName,
        string? folderId,
        CancellationToken cancellationToken
    )
    {
        using var httpClient = httpClientProvider.GetClient(UploadHttpClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://{uploadServer.Url}/upload.cgi?id={Uri.EscapeDataString(uploadServer.Id)}"
        );

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        request.Content = new FichierUploadContent(
            stream: stream,
            fileName: fileName,
            folderId: ParseFolderId(folderId)
        );

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );

        if ((int)response.StatusCode is >= 300 and < 400)
        {
            var location = response.Headers.Location?.ToString();

            if (
                string.IsNullOrWhiteSpace(location)
                || !location.Contains(
                    $"/end.pl?xid={uploadServer.Id}",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new HttpRequestException(
                    $"1fichier upload returned redirect without expected end.pl location. Status code: {response.StatusCode}, Location: {location}"
                );
            }

            return;
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        ThrowIfApiKeyRejected(response.StatusCode, content);

        throw new HttpRequestException(
            $"1fichier upload failed with status code {(int)response.StatusCode} ({response.StatusCode}): {content}"
        );
    }

    private async Task<GetUploadServerResponse> GetUploadServerAsync(
        FichierConfig config,
        CancellationToken cancellationToken
    )
    {
        using var httpClient = httpClientProvider.GetClient(UploadHttpClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{ApiBaseUrl}/upload/get_upload_server.cgi"
        );

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            ThrowIfApiKeyRejected(response.StatusCode, content);

            throw new HttpRequestException(
                $"1fichier upload server request failed with status code {response.StatusCode}: {content}"
            );
        }

        return JsonSerializer.Deserialize<GetUploadServerResponse>(content, JsonSerializerOptions)
            ?? throw new HttpRequestException("1fichier returned an empty upload server response");
    }

    private async Task<EndUploadResponse> EndUploadAsync(
        GetUploadServerResponse uploadServer,
        CancellationToken cancellationToken
    )
    {
        using var httpClient = httpClientProvider.GetClient(UploadHttpClientName);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://{uploadServer.Url}/end.pl?xid={Uri.EscapeDataString(uploadServer.Id)}"
        );

        request.Headers.Add("JSON", "1");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        var endUploadResponse = JsonSerializer.Deserialize<EndUploadResponse>(
            content,
            JsonSerializerOptions
        ) ?? throw new HttpRequestException("1fichier returned an empty upload result");

        endUploadResponse.RawContent = content;

        return endUploadResponse;
    }

    private async Task<Dictionary<string, LinkState>> GetLinkStatesByFileUrlAsync(
        IReadOnlyList<string> fileUrls,
        CancellationToken cancellationToken
    )
    {
        var linkStatesByFileUrl = new Dictionary<string, LinkState>();

        foreach (var fileUrlBatch in fileUrls.Distinct().Chunk(MaxLinksPerCheckLinksRequest))
        {
            var responseContent = await SendCheckLinksRequestAsync(fileUrlBatch, cancellationToken);
            var linkStatesByFileId = ParseCheckLinksResponse(responseContent);

            foreach (var fileUrl in fileUrlBatch)
            {
                linkStatesByFileUrl[fileUrl] = linkStatesByFileId.TryGetValue(
                    GetFileId(fileUrl),
                    out var linkState
                )
                    ? linkState
                    : throw new HttpRequestException(
                        $"1fichier link check returned no result for {fileUrl}. Response: {responseContent}"
                    );
            }
        }

        return linkStatesByFileUrl;
    }

    private async Task<string> SendCheckLinksRequestAsync(
        IReadOnlyList<string> fileUrls,
        CancellationToken cancellationToken
    )
    {
        using var httpClient = httpClientProvider.GetClient(CheckLinksHttpClientName);
        using var content = new FormUrlEncodedContent(
            fileUrls.Select(fileUrl => new KeyValuePair<string, string>("links[]", fileUrl))
        );
        using var response = await httpClient.PostAsync(CheckLinksUrl, content, cancellationToken);

        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException(
                $"1fichier link check failed with status code {response.StatusCode}: {responseContent}",
                inner: null,
                statusCode: response.StatusCode
            );
        }

        return responseContent;
    }

    private static Dictionary<string, LinkState> ParseCheckLinksResponse(string responseContent)
    {
        return responseContent
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(';'))
            .ToDictionary(fields => GetFileId(fields[0]), ParseCheckLinksResponseFields);
    }

    private static LinkState ParseCheckLinksResponseFields(string[] fields)
    {
        if (fields.Length == 4 && fields[1].Length == 0 && fields[2].Length == 0)
        {
            return fields[3] switch
            {
                "NOT FOUND" or "BAD LINK" => new LinkState(IsOnline: false, SizeBytes: null),
                "PRIVATE" => new LinkState(IsOnline: true, SizeBytes: null),
                _ => throw new HttpRequestException(
                    $"1fichier link check returned an unknown status: {string.Join(';', fields)}"
                ),
            };
        }

        if (fields.Length >= 3 && long.TryParse(fields.Last(), out var sizeBytes))
        {
            return new LinkState(
                IsOnline: true,
                SizeBytes: sizeBytes,
                FileName: string.Join(';', fields.Skip(1).Take(fields.Length - 2))
            );
        }

        throw new HttpRequestException(
            $"1fichier link check returned an unexpected line: {string.Join(';', fields)}"
        );
    }

    private async Task<RootFolderList> GetRootFolderListAsync(
        string apiKey,
        CancellationToken cancellationToken
    )
    {
        if (rootFolderListPerApiKey.TryGetValue(apiKey, out var cachedRootFolderList))
        {
            return cachedRootFolderList;
        }

        FolderListResponse rootFolder;

        try
        {
            rootFolder = await SendApiRequestAsync(() =>
                api.GetFolderListAsync(
                    GetAuthorizationHeader(apiKey),
                    new FolderListRequest { FolderId = RootFolderId },
                    cancellationToken
                )
            );
        }
        catch (ApiException exception)
            when (exception.StatusCode == HttpStatusCode.Forbidden
                && TryDeserializeErrorResponse(exception.Content)
                    ?.Message?.StartsWith(AccountLockedMessage, StringComparison.Ordinal) == true
            )
        {
            logger.LogWarning(
                "Skipped the empty folder check on 1fichier because the account is locked: {ErrorContent}",
                exception.Content
            );

            var lockedAccountFolderList = new RootFolderList(FolderIds: [], IsComplete: false);
            rootFolderListPerApiKey[apiKey] = lockedAccountFolderList;

            return lockedAccountFolderList;
        }
        catch (ApiException exception)
        {
            throw new HttpRequestException(
                $"1fichier root folder list failed with status code {(int)exception.StatusCode}: {exception.Content}",
                exception,
                exception.StatusCode
            );
        }

        EnsureOk(rootFolder.Status, rootFolder.Message, "1fichier folder list failed");

        var rootFolderList = new RootFolderList(
            FolderIds: rootFolder
                .SubFolders.Where(folder => folder.Id is not null)
                .Select(folder => folder.Id!.Value.ToString(CultureInfo.InvariantCulture))
                .ToHashSet(StringComparer.Ordinal),
            IsComplete: rootFolder.SubFolders.Count < MaxListedFolders
        );

        rootFolderListPerApiKey[apiKey] = rootFolderList;

        return rootFolderList;
    }

    private static string GetFileId(string fileUrl)
    {
        var query = fileUrl[(fileUrl.IndexOf('?') + 1)..];
        var separatorIndex = query.IndexOf('&');

        return separatorIndex < 0 ? query : query[..separatorIndex];
    }

    private static async Task<TResponse> SendApiRequestAsync<TResponse>(
        Func<Task<TResponse>> sendRequest
    )
    {
        try
        {
            return await sendRequest();
        }
        catch (ApiException exception)
        {
            ThrowIfApiKeyRejected(exception.StatusCode, exception.Content);

            throw;
        }
    }

    private static void ThrowIfApiKeyRejected(HttpStatusCode? statusCode, string? responseContent)
    {
        var response = TryDeserializeErrorResponse(responseContent);

        if (
            response?.Message is null
            || !string.Equals(response.Status, "KO", StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        var isApiKeyRejected = statusCode switch
        {
            HttpStatusCode.Forbidden => response.Message.StartsWith(
                "No such user",
                StringComparison.Ordinal
            ),
            HttpStatusCode.Unauthorized => response.Message.StartsWith(
                "Not authenticated",
                StringComparison.Ordinal
            ),
            _ => false,
        };

        if (isApiKeyRejected)
        {
            throw new HosterCredentialsRejectedException(response.Message);
        }
    }

    private static ErrorResponse? TryDeserializeErrorResponse(string? responseContent)
    {
        if (string.IsNullOrWhiteSpace(responseContent))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(
                responseContent,
                JsonSerializerOptions
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string GetAuthorizationHeader(string apiKey)
    {
        return $"Bearer {apiKey}";
    }

    private static int ParseFolderId(string? folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            return RootFolderId;
        }

        return int.TryParse(folderId, out var parsedFolderId)
            ? parsedFolderId
            : throw new ArgumentException(
                $"Invalid 1fichier folder id: {folderId}",
                nameof(folderId)
            );
    }

    private static void EnsureOk(string? status, string? message, string errorPrefix)
    {
        if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
        {
            throw new HttpRequestException(
                $"{errorPrefix}: {message ?? status ?? "unknown error"}"
            );
        }
    }

    private static bool IsValidUploadId(string uploadId)
    {
        return !string.IsNullOrWhiteSpace(uploadId)
            && uploadId.Length <= 10
            && uploadId.All(char.IsLetterOrDigit);
    }

    private sealed record LinkState(bool IsOnline, long? SizeBytes, string? FileName = null);

    private sealed class FichierUploadContent : HttpContent
    {
        private readonly Stream stream;
        private readonly string boundary;
        private readonly byte[] prefixBytes;
        private readonly byte[] suffixBytes;

        public FichierUploadContent(Stream stream, string fileName, int folderId)
        {
            this.stream = stream;
            boundary = "------------------------" + Guid.NewGuid().ToString("N")[..16];

            Headers.ContentType = MediaTypeHeaderValue.Parse(
                $"multipart/form-data; boundary={boundary}"
            );

            prefixBytes = Encoding.ASCII.GetBytes(
                $"--{boundary}\r\n"
                    + "Content-Disposition: form-data; name=\"did\"\r\n"
                    + "\r\n"
                    + $"{folderId}\r\n"
                    + $"--{boundary}\r\n"
                    + $"Content-Disposition: form-data; name=\"file[]\"; filename=\"{EscapeQuotedString(fileName)}\"\r\n"
                    + "\r\n"
            );

            suffixBytes = Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n");
        }

        protected override Task SerializeToStreamAsync(
            Stream targetStream,
            TransportContext? context
        )
        {
            return SerializeToStreamAsync(targetStream, context, CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(
            Stream targetStream,
            TransportContext? context,
            CancellationToken cancellationToken
        )
        {
            await targetStream.WriteAsync(prefixBytes, cancellationToken);
            await stream.CopyToAsync(targetStream, cancellationToken);
            await targetStream.WriteAsync(suffixBytes, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            if (!stream.CanSeek)
            {
                length = 0;
                return false;
            }

            length = prefixBytes.Length + (stream.Length - stream.Position) + suffixBytes.Length;
            return true;
        }

        private static string EscapeQuotedString(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }

    private sealed record RootFolderList(HashSet<string> FolderIds, bool IsComplete);
}
