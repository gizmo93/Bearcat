using System.Net;
using Bearcat.Abstractions.Hoster.Dto;
using Bearcat.Abstractions.Hoster.Exceptions;
using Bearcat.Abstractions.Transfers;
using Bearcat.Hosters.DDownload;
using Bearcat.Hosters.DDownload.Api;
using Bearcat.Hosters.Shared.XFilesharing.Api;
using Microsoft.Extensions.Logging;
using Moq;
using Shouldly;

namespace Bearcat.Hosters.UnitTest.DDownload;

public class DDownloadTest
{
    private readonly List<string> temporaryFiles = [];
    private Mock<IDDownloadApiClient> apiClientMock = null!;
    private Hosters.DDownload.DDownload service = null!;

    [SetUp]
    public void SetUp()
    {
        apiClientMock = new Mock<IDDownloadApiClient>(MockBehavior.Strict);
        var loggerMock = new Mock<ILogger<Hosters.DDownload.DDownload>>();
        service = new Hosters.DDownload.DDownload(apiClientMock.Object, loggerMock.Object)
        {
            UploadRetryDelay = TimeSpan.Zero,
        };
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var temporaryFile in temporaryFiles.Where(File.Exists))
        {
            File.Delete(temporaryFile);
        }
    }

    [Test]
    public async Task UploadFileAsync_ApiUploadSucceeds_ReturnsDownloadUrl()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(Id: 17, FullFileName: filePath, UploadId: 117);
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.OK,
                    UploadUrl = "https://upload.ddownload.test",
                    SessionId = "session-id",
                }
            );

        apiClientMock
            .Setup(x =>
                x.UploadFileAsync(
                    It.IsAny<Stream>(),
                    Path.GetFileName(filePath),
                    "https://upload.ddownload.test",
                    "session-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new UploadFileResponse { FileCode = "abc123", FileStatus = "OK" });

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.ShouldNotBeNull();
        result.IsSuccess.ShouldBeTrue();
        result.FileUrl.ShouldBe("https://ddownload.com/abc123");
        result.ErrorMessages.ShouldBeEmpty();
    }

    [Test]
    public async Task UploadFileAsync_FolderIdProvided_MovesUploadedFileToFolder()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(
            Id: 19,
            FullFileName: filePath,
            UploadId: 119,
            FolderId: "folder-id"
        );
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.OK,
                    UploadUrl = "https://upload.ddownload.test",
                    SessionId = "session-id",
                }
            );
        apiClientMock
            .Setup(x =>
                x.UploadFileAsync(
                    It.IsAny<Stream>(),
                    Path.GetFileName(filePath),
                    "https://upload.ddownload.test",
                    "session-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new UploadFileResponse { FileCode = "abc123", FileStatus = "OK" });
        apiClientMock
            .Setup(x =>
                x.SetFileFolderAsync(
                    "api-key",
                    "abc123",
                    "folder-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(Task.CompletedTask);

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.IsSuccess.ShouldBeTrue();
        apiClientMock.Verify(
            x =>
                x.SetFileFolderAsync(
                    "api-key",
                    "abc123",
                    "folder-id",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task UploadFileAsync_FolderMoveFailsButFileExists_KeepsUploadWithoutRetrying()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(
            Id: 21,
            FullFileName: filePath,
            UploadId: 121,
            FolderId: "folder-id"
        );
        var config = new DDownloadConfig { ApiKey = "api-key" };

        SetUpUploadReturningFileCode(filePath, "abc123");
        apiClientMock
            .Setup(x =>
                x.SetFileFolderAsync(
                    "api-key",
                    "abc123",
                    "folder-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(
                new InvalidOperationException(
                    "XFilesharing file folder update failed: Invalid file code"
                )
            );
        apiClientMock
            .Setup(x =>
                x.FilesExistAsync(
                    "api-key",
                    It.Is<IReadOnlySet<string>>(fileCodes =>
                        fileCodes.Count == 1 && fileCodes.Contains("abc123")
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<string, XFilesharingFileStatus>
                {
                    ["abc123"] = new(Exists: true, DownloadCount: null),
                }
            );

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.FileUrl.ShouldBe("https://ddownload.com/abc123");
        apiClientMock.Verify(
            x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Test]
    public async Task UploadFileAsync_FolderMoveFailsAndFileDoesNotExist_RetriesUploadWithClearMessage()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(
            Id: 22,
            FullFileName: filePath,
            UploadId: 122,
            FolderId: "folder-id"
        );
        var config = new DDownloadConfig { ApiKey = "api-key" };
        const string expectedErrorMessage =
            "The hoster returned file code abc123 for the upload, but the file does not exist on the hoster (XFilesharing file folder update failed: Invalid file code)";

        SetUpUploadReturningFileCode(filePath, "abc123");
        apiClientMock
            .Setup(x =>
                x.SetFileFolderAsync(
                    "api-key",
                    "abc123",
                    "folder-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(
                new InvalidOperationException(
                    "XFilesharing file folder update failed: Invalid file code"
                )
            );
        apiClientMock
            .Setup(x =>
                x.FilesExistAsync(
                    "api-key",
                    It.IsAny<IReadOnlySet<string>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<string, XFilesharingFileStatus>
                {
                    ["abc123"] = new(Exists: false, DownloadCount: null),
                }
            );

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorMessages.ShouldBe(Enumerable.Repeat(expectedErrorMessage, 5).ToList());
        apiClientMock.Verify(
            x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()),
            Times.Exactly(5)
        );
    }

    [Test]
    public async Task UploadFileAsync_PremiumOnlyDownload_SetsFilePremiumOnlyProperty()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(
            Id: 20,
            FullFileName: filePath,
            UploadId: 120,
            PremiumOnlyDownload: true
        );
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.OK,
                    UploadUrl = "https://upload.ddownload.test",
                    SessionId = "session-id",
                }
            );

        apiClientMock
            .Setup(x =>
                x.UploadFileAsync(
                    It.IsAny<Stream>(),
                    Path.GetFileName(filePath),
                    "https://upload.ddownload.test",
                    "session-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new UploadFileResponse { FileCode = "abc123", FileStatus = "OK" });

        apiClientMock
            .Setup(x =>
                x.SetFilePropertiesAsync("api-key", "abc123", true, It.IsAny<CancellationToken>())
            )
            .Returns(Task.CompletedTask);

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.IsSuccess.ShouldBeTrue();
        apiClientMock.Verify(
            x => x.SetFilePropertiesAsync("api-key", "abc123", true, It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Test]
    public async Task UploadFileAsync_RequestUploadFails_ReturnsFailureAndRetriesFiveTimes()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(Id: 18, FullFileName: filePath, UploadId: 118);
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.InternalServerError,
                    Msg = "temporary upload error",
                }
            );

        // Act
        var result = await service.UploadFileAsync(
            fileDto,
            config,
            NullTransferProgress.Instance,
            CancellationToken.None
        );

        // Assert
        result.ShouldNotBeNull();
        result.IsSuccess.ShouldBeFalse();
        result.FileUrl.ShouldBeNull();
        result.ErrorMessages.ShouldBe([
            "temporary upload error",
            "temporary upload error",
            "temporary upload error",
            "temporary upload error",
            "temporary upload error",
        ]);
        apiClientMock.Verify(
            x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()),
            Times.Exactly(5)
        );
        apiClientMock.Verify(
            x =>
                x.UploadFileAsync(
                    It.IsAny<Stream>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Test]
    public async Task UploadFileAsync_UploadServerRejectsKey_ThrowsWithoutRetrying()
    {
        // Arrange
        var filePath = CreateTemporaryFile("upload-content");
        var fileDto = new FileDto(Id: 19, FullFileName: filePath, UploadId: 119);
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.BadRequest,
                    Msg = "Invalid key",
                }
            );

        // Act
        var exception = await Should.ThrowAsync<HosterCredentialsRejectedException>(() =>
            service.UploadFileAsync(
                fileDto,
                config,
                NullTransferProgress.Instance,
                CancellationToken.None
            )
        );

        // Assert
        exception.Message.ShouldBe("Invalid key");
        apiClientMock.Verify(
            x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Test]
    public async Task CheckFilesExistAsync_CredentialsRejected_ThrowsHosterCredentialsRejected()
    {
        // Arrange
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x =>
                x.FilesExistAsync(
                    "api-key",
                    It.IsAny<IReadOnlySet<string>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new HosterCredentialsRejectedException("Invalid key"));

        // Act
        var exception = await Should.ThrowAsync<HosterCredentialsRejectedException>(() =>
            service.CheckFilesExistAsync(
                config,
                [new FileUrlToCheckDto("https://www.ddownload.com/file-code", null)],
                CancellationToken.None
            )
        );

        // Assert
        exception.Message.ShouldBe("Invalid key");
    }

    [Test]
    public async Task CheckFilesExistAsync_ApiReturnsFileCodeStatuses_MapsStatusesToOriginalUrls()
    {
        // Arrange
        var config = new DDownloadConfig { ApiKey = "api-key" };
        var fileUrls = new[]
        {
            "https://www.ddownload.com/online-code",
            "https://www.ddownload.com/offline-code",
        };

        apiClientMock
            .Setup(x =>
                x.FilesExistAsync(
                    "api-key",
                    It.Is<IReadOnlySet<string>>(codes =>
                        codes.Count == 2
                        && codes.Contains("online-code")
                        && codes.Contains("offline-code")
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<string, XFilesharingFileStatus>
                {
                    ["online-code"] = new(Exists: true, DownloadCount: 150),
                    ["offline-code"] = new(Exists: false, DownloadCount: null),
                }
            );

        // Act
        var result = await service.CheckFilesExistAsync(
            config,
            fileUrls.Select(url => new FileUrlToCheckDto(url, null)).ToList(),
            CancellationToken.None
        );

        // Assert
        result.ShouldNotBeNull();
        result.IsSuccess.ShouldBeTrue();
        result.StatusPerFileUrl[fileUrls[0]].ShouldBeTrue();
        result.StatusPerFileUrl[fileUrls[1]].ShouldBeFalse();
        result.DownloadCountPerFileUrl.ShouldNotBeNull();
        result.DownloadCountPerFileUrl[fileUrls[0]].ShouldBe(150);
        result.DownloadCountPerFileUrl.ShouldNotContainKey(fileUrls[1]);
        result.ErrorMessages.ShouldBeEmpty();
    }

    [Test]
    public async Task CheckFilesExistAsync_ApiThrows_ReturnsFailure()
    {
        // Arrange
        var config = new DDownloadConfig { ApiKey = "api-key" };
        var fileUrls = new[] { "https://www.ddownload.com/file-code" };

        apiClientMock
            .Setup(x =>
                x.FilesExistAsync(
                    "api-key",
                    It.IsAny<IReadOnlySet<string>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("ddownload unavailable"));

        // Act
        var result = await service.CheckFilesExistAsync(
            config,
            fileUrls.Select(url => new FileUrlToCheckDto(url, null)).ToList(),
            CancellationToken.None
        );

        // Assert
        result.ShouldNotBeNull();
        result.IsSuccess.ShouldBeFalse();
        result.StatusPerFileUrl.ShouldBeEmpty();
        result.ErrorMessages.ShouldBe(["ddownload unavailable"]);
    }

    [Test]
    public async Task TryLoginAsync_ApiThrows_ReturnsFailure()
    {
        // Arrange
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.GetAccountInfoAsync("api-key", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("login failed"));

        // Act
        var result = await service.TryLoginAsync(config, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.IsSuccess.ShouldBeFalse();
        result.ErrorMessage.ShouldBe("login failed");
    }

    [Test]
    public async Task GetFolderContentStatesAsync_OneFolderRequestFails_OmitsFolderAndReturnsOthers()
    {
        // Arrange
        var config = new DDownloadConfig { ApiKey = "api-key" };

        apiClientMock
            .Setup(x => x.GetFolderContentStateAsync("api-key", "1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(HosterFolderContentState.Empty);

        apiClientMock
            .Setup(x => x.GetFolderContentStateAsync("api-key", "2", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("folder list failed"));

        apiClientMock
            .Setup(x => x.GetFolderContentStateAsync("api-key", "3", It.IsAny<CancellationToken>()))
            .ReturnsAsync(HosterFolderContentState.NotEmpty);

        // Act
        var result = await service.GetFolderContentStatesAsync(
            folderIds: ["1", "2", "3"],
            hosterConfig: config,
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new HosterFolderContentStateDto("1", HosterFolderContentState.Empty),
            new HosterFolderContentStateDto("3", HosterFolderContentState.NotEmpty),
        ]);
    }

    private void SetUpUploadReturningFileCode(string filePath, string fileCode)
    {
        apiClientMock
            .Setup(x => x.RequestUploadAsync("api-key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new RequestUploadResponse
                {
                    Status = (int)HttpStatusCode.OK,
                    UploadUrl = "https://upload.ddownload.test",
                    SessionId = "session-id",
                }
            );
        apiClientMock
            .Setup(x =>
                x.UploadFileAsync(
                    It.IsAny<Stream>(),
                    Path.GetFileName(filePath),
                    "https://upload.ddownload.test",
                    "session-id",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new UploadFileResponse { FileCode = fileCode, FileStatus = "OK" });
    }

    private string CreateTemporaryFile(string content)
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");
        File.WriteAllText(filePath, content);
        temporaryFiles.Add(filePath);
        return filePath;
    }
}
