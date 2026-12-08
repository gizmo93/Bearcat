using System.Globalization;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageUploads.Dto;
using Bearcat.Domain.UseCases.ManageUploads.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.Infrastructure.IntegrationTest.Database.MaterializedValues;
using Bearcat.IntegrationTest.Utils;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class UploadReadRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime Midnight = new(2026, 9, 30, 0, 0, 0, DateTimeKind.Utc);

    private UploadReadRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        repository = new UploadReadRepository(DbContext);
    }

    [Test]
    public async Task SearchUploadsAsync_NoFilter_ReturnsAllUploadsOrderedByCreatedAtDescending()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(6);
        result
            .Items.Select(item => item.UploadId)
            .ShouldBe([
                uploads.LatestUploadOfSecondHoster.Id,
                uploads.PendingUpload.Id,
                uploads.UploadedJustAfterMidnight.Id,
                uploads.OfflineUpload.Id,
                uploads.UploadedAtMidnight.Id,
                uploads.UploadedBeforeMidnight.Id,
            ]);
    }

    [Test]
    public async Task SearchUploadsAsync_UploadedAfterMidnight_ReturnsLaterUploadsOrderedByUploadedAt()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(UploadedAfter: Midnight),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(3);
        result
            .Items.Select(item => item.UploadId)
            .ShouldBe([
                uploads.UploadedJustAfterMidnight.Id,
                uploads.OfflineUpload.Id,
                uploads.LatestUploadOfSecondHoster.Id,
            ]);
    }

    [Test]
    public async Task SearchUploadsAsync_UploadOnOtherHosterRegistrationThanItsUploadConfig_FiltersByHosterRegistrationOfUpload()
    {
        // Arrange
        var upload = await AddUploadOnOtherHosterRegistrationThanItsUploadConfigAsync();

        // Act
        var resultOfHosterRegistrationOfUpload = await repository.SearchUploadsAsync(
            new UploadSearchQuery(HosterRegistrationId: upload.HosterRegistrationId),
            CancellationToken.None
        );
        var resultOfHosterRegistrationOfUploadConfig = await repository.SearchUploadsAsync(
            new UploadSearchQuery(HosterRegistrationId: upload.UploadConfig.HosterRegistrationId),
            CancellationToken.None
        );

        // Assert
        resultOfHosterRegistrationOfUpload
            .Items.Select(item => item.UploadId)
            .ShouldBe([upload.Id]);
        resultOfHosterRegistrationOfUploadConfig.Items.ShouldBeEmpty();
    }

    [Test]
    public async Task GetUploadAsync_UploadOnOtherHosterRegistrationThanItsUploadConfig_ProjectsHosterRegistrationOfUpload()
    {
        // Arrange
        var upload = await AddUploadOnOtherHosterRegistrationThanItsUploadConfigAsync();

        // Act
        var result = await repository.GetUploadAsync(upload.Id, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.HosterRegistrationId.ShouldBe(upload.HosterRegistrationId);
        result.HosterRegistrationName.ShouldBe("Holding hoster");
    }

    [Test]
    public async Task SearchUploadsAsync_SecondPage_ReturnsRemainingUploadAndTotalCount()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(PageIndex: 1, PageSize: 5),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(6);
        result.PageIndex.ShouldBe(1);
        result.PageSize.ShouldBe(5);
        result.Items.Select(item => item.UploadId).ShouldBe([uploads.UploadedBeforeMidnight.Id]);
    }

    [Test]
    public async Task SearchUploadsAsync_SearchTermMatchesHosterFileLinkWithNonAsciiCharacterInDifferentCase_ReturnsUpload()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(SearchTerm: "übersicht.PART2"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Select(item => item.UploadId).ShouldBe([uploads.OfflineUpload.Id]);
    }

    [Test]
    public async Task SearchUploadsAsync_SearchTermIsUploadIdWithHashPrefix_ReturnsUpload()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(SearchTerm: $"#{uploads.PendingUpload.Id}"),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result.Items.Select(item => item.UploadId).ShouldBe([uploads.PendingUpload.Id]);
    }

    [Test]
    public async Task SearchUploadsAsync_SearchTermIsUploadIdWithoutHashPrefix_ContainsUpload()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(
                SearchTerm: uploads.LatestUploadOfSecondHoster.Id.ToString(
                    CultureInfo.InvariantCulture
                )
            ),
            CancellationToken.None
        );

        // Assert
        result
            .Items.Select(item => item.UploadId)
            .ShouldContain(uploads.LatestUploadOfSecondHoster.Id);
    }

    [Test]
    public async Task SearchUploadsAsync_SearchTermAndFilters_ReturnsUploadsMatchingAll()
    {
        // Arrange
        var uploads = await AddSearchUploadsAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new UploadSearchQuery(
                SearchTerm: "bearcat.first",
                HosterRegistrationId: uploads.SecondHosterRegistrationId,
                ReleaseGroupId: uploads.FirstReleaseGroupId
            ),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(1);
        result
            .Items.Select(item => item.UploadId)
            .ShouldBe([uploads.LatestUploadOfSecondHoster.Id]);
    }

    [Test]
    public async Task GetRunningUploadsAsync_UploadsInAllStates_ReturnsPendingUploadingAndCancellationRequestedUploads()
    {
        // Arrange
        var uploads = await AddRunningUploadsAsync();

        // Act
        var result = await repository.GetRunningUploadsAsync(CancellationToken.None);

        // Assert
        result
            .Select(item => item.UploadId)
            .ShouldBe(
                [
                    uploads.PendingUploadWithoutArchive.Id,
                    uploads.UploadingUpload.Id,
                    uploads.CancellationRequestedUpload.Id,
                ],
                ignoreOrder: true
            );
    }

    [Test]
    public async Task GetRunningUploadsAsync_UploadingUploadWithArchive_ReturnsProjectedFieldsAndArchiveFilesWithOwnUploadedFileState()
    {
        // Arrange
        var uploads = await AddRunningUploadsAsync();

        // Act
        var result = await repository.GetRunningUploadsAsync(CancellationToken.None);

        // Assert
        var uploadingUpload = result.Single(item => item.UploadId == uploads.UploadingUpload.Id);
        uploadingUpload.ReleaseId.ShouldBe(uploads.ReleaseId);
        uploadingUpload.ReleaseName.ShouldBe("Bearcat.Running.2026-GRP");
        uploadingUpload.UploadConfigName.ShouldBe("Running upload");
        uploadingUpload.HosterRegistrationName.ShouldBe("Running hoster");
        uploadingUpload.UploadState.ShouldBe(UploadState.Uploading);
        uploadingUpload.Files.ShouldBe([
            new RunningUploadReadModel.FileReadModel("running.part1.rar", OnlineState.Online),
            new RunningUploadReadModel.FileReadModel(
                "running.part2.rar",
                UploadedFileOnlineState: null
            ),
        ]);
    }

    [Test]
    public async Task GetRunningUploadsAsync_VideoUploadWithRetriedUploadedFile_ReturnsVideoFileOnceWithStateOfFirstUploadedFile()
    {
        // Arrange
        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.VideoFiles,
            Release = CreateRelease("Bearcat.Video.2026-GRP"),
            HosterRegistration = CreateHosterRegistration("Video hoster"),
            Name = "Video upload",
        };
        var videoUpload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight,
            uploadedAt: null,
            UploadState.Uploading,
            OnlineState.Unknown,
            upload =>
                upload.UploadedFiles = [
                    CreateUploadedFileOfVideoFile(
                        "Bearcat.Video.2026-GRP/main.mkv",
                        OnlineState.Online
                    ),
                    CreateUploadedFileOfVideoFile(
                        "Bearcat.Video.2026-GRP/main.mkv",
                        OnlineState.Offline
                    ),
                ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetRunningUploadsAsync(CancellationToken.None);

        // Assert
        var runningUpload = result.ShouldHaveSingleItem();
        runningUpload.UploadId.ShouldBe(videoUpload.Id);
        runningUpload.Files.ShouldBe([
            new RunningUploadReadModel.FileReadModel(
                "Bearcat.Video.2026-GRP/main.mkv",
                OnlineState.Online
            ),
        ]);
    }

    [Test]
    public async Task GetRunningUploadsAsync_UploadsCreatedBeforeAndAfterFinishedUploadOfSameRelease_ReturnsReuploadFlagPrioritizedAtAndReleaseDownloadCount()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Reupload hoster");
        var release = CreateRelease("Bearcat.Reupload.2026-GRP");
        var archiveConfig = CreateArchiveConfig(release);
        var uploadConfig = CreateUploadConfig(release, archiveConfig, hoster, "Reupload upload");
        var otherRelease = CreateRelease("Bearcat.Initial.2026-GRP");
        var otherUploadConfig = CreateUploadConfig(
            otherRelease,
            CreateArchiveConfig(otherRelease),
            hoster,
            "Initial upload"
        );
        DbContext.AddRange(uploadConfig, otherUploadConfig);
        await DbContext.SaveChangesAsync();

        var uploadCreatedBeforeFinishedUpload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddMinutes(-1),
            uploadedAt: null,
            UploadState.Pending,
            OnlineState.Unknown
        );
        var downloadedUploadedFile = CreateUploadedFileOfVideoFile(
            "part2.mkv",
            OnlineState.Offline
        );
        downloadedUploadedFile.DownloadCount = 8;
        await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddMinutes(-2),
            uploadedAt: Midnight,
            UploadState.Completed,
            OnlineState.Offline,
            upload =>
                upload.UploadedFiles = [
                    CreateUploadedFileOfVideoFile("part1.mkv", OnlineState.Offline),
                    downloadedUploadedFile,
                ]
        );
        var reupload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddMinutes(1),
            uploadedAt: null,
            UploadState.Pending,
            OnlineState.Unknown,
            upload => upload.PrioritizedAt = Midnight.AddMinutes(2)
        );
        var uploadOfOtherRelease = await AddUploadAsync(
            otherUploadConfig,
            createdAt: Midnight.AddMinutes(1),
            uploadedAt: null,
            UploadState.Uploading,
            OnlineState.Unknown
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetRunningUploadsAsync(CancellationToken.None);

        // Assert
        result
            .Select(item =>
                (item.UploadId, item.IsReupload, item.PrioritizedAt, item.ReleaseDownloadCount)
            )
            .ShouldBe(
                [
                    (uploadCreatedBeforeFinishedUpload.Id, false, null, 8L),
                    (reupload.Id, true, Midnight.AddMinutes(2), 8L),
                    (uploadOfOtherRelease.Id, false, null, 0L),
                ],
                ignoreOrder: true
            );
    }

    [Test]
    public async Task GetUploadAsync_UnassignedUploadOfHosterAccountPool_ReturnsPoolWithoutHosterRegistration()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        var hosterAccountPool = testData.AddHosterAccountPool(
            "Pool",
            testData.AddHosterRegistration("Member")
        );
        var upload = testData.AddUnassignedUpload(
            testData.AddHosterAccountPoolUploadConfig(
                testData.AddRelease("Release"),
                hosterAccountPool
            ),
            UploadState.WaitingForArchive
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetUploadAsync(upload.Id, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.HosterRegistrationId.ShouldBeNull();
        result.HosterRegistrationName.ShouldBeNull();
        result.HosterAccountPoolId.ShouldBe(hosterAccountPool.Id);
        result.HosterAccountPoolName.ShouldBe("Pool");
    }

    [Test]
    public async Task GetRunningUploadsAsync_UnassignedPendingUploadOfHosterAccountPool_ReturnsPoolNameWithoutHosterRegistration()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        testData.AddUnassignedUpload(
            testData.AddHosterAccountPoolUploadConfig(
                testData.AddRelease("Release"),
                testData.AddHosterAccountPool("Pool", testData.AddHosterRegistration("Member"))
            ),
            UploadState.Pending
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetRunningUploadsAsync(CancellationToken.None);

        // Assert
        var upload = result.ShouldHaveSingleItem();
        upload.HosterRegistrationName.ShouldBeNull();
        upload.HosterAccountPoolName.ShouldBe("Pool");
    }

    [Test]
    public async Task SearchUploadsAsync_AndGetUploadAsync_FailedUploadedFiles_SummarizesFileErrorsPerUpload()
    {
        // Arrange
        var release = CreateRelease("Bearcat.FailedFiles.2026-GRP");
        var archiveConfig = CreateArchiveConfig(release);
        var hoster = CreateHosterRegistration("Hoster");
        var uploadConfig = CreateUploadConfig(release, archiveConfig, hoster, "Upload");
        var archive = new Archive
        {
            ArchiveConfig = archiveConfig,
            ArchiveFolderPath = "/tmp/archives/failed",
            CreatedAt = Midnight,
            ArchiveState = ArchiveState.Created,
            ArchiveFileSizeMb = 100,
        };
        DbContext.AddRange(uploadConfig, archive);
        await DbContext.SaveChangesAsync();

        var firstFailed = CreateUploadedFile(archive, "part1.rar");
        firstFailed.HosterFileLink = string.Empty;
        firstFailed.ErrorMessages = ["Connection reset", "HTTP 503", "HTTP 503"];

        var secondFailed = CreateUploadedFile(archive, "part2.rar");
        secondFailed.HosterFileLink = string.Empty;
        secondFailed.ErrorMessages = ["HTTP 503"];

        var succeeded = CreateUploadedFile(archive, "part3.rar");
        succeeded.ErrorMessages = [];

        var upload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight,
            uploadedAt: null,
            UploadState.Failed,
            OnlineState.PartiallyOnline,
            item =>
            {
                item.Archive = archive;
                item.UploadedFiles = [firstFailed, secondFailed, succeeded];
            }
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var searchResult = await repository.SearchUploadsAsync(
            new UploadSearchQuery(UploadState: UploadState.Failed),
            CancellationToken.None
        );
        var singleResult = await repository.GetUploadAsync(upload.Id, CancellationToken.None);

        // Assert
        var searchedUpload = searchResult.Items.ShouldHaveSingleItem();
        searchedUpload.FileErrors.ShouldNotBeNull();
        searchedUpload.FileErrors.FailedFileCount.ShouldBe(2);
        searchedUpload
            .FileErrors.ErrorMessages.Select(error => (error.Message, error.FileCount))
            .ShouldBe([("HTTP 503", 2), ("Connection reset", 1)]);

        singleResult.ShouldNotBeNull();
        singleResult.FileErrors.ShouldNotBeNull();
        singleResult.FileErrors.FailedFileCount.ShouldBe(2);
        singleResult.FileErrors.ErrorMessages.ShouldBe(searchedUpload.FileErrors.ErrorMessages);
    }

    private async Task<RunningUploads> AddRunningUploadsAsync()
    {
        var hoster = CreateHosterRegistration("Running hoster");
        var release = CreateRelease("Bearcat.Running.2026-GRP");
        var archiveConfig = CreateArchiveConfig(release);
        var uploadConfig = CreateUploadConfig(release, archiveConfig, hoster, "Running upload");
        var firstArchiveFile = new ArchiveFile { FullFileName = "running.part1.rar" };
        var secondArchiveFile = new ArchiveFile { FullFileName = "running.part2.rar" };
        var archive = new Archive
        {
            ArchiveConfig = archiveConfig,
            ArchiveFolderPath = "/tmp/archives/running",
            CreatedAt = Midnight,
            ArchiveState = ArchiveState.Created,
            ArchiveFileSizeMb = 100,
            ArchiveFiles = [secondArchiveFile, firstArchiveFile],
        };

        DbContext.AddRange(uploadConfig, archive);
        await DbContext.SaveChangesAsync();

        await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight,
            uploadedAt: Midnight,
            UploadState.Completed,
            OnlineState.Offline,
            upload =>
            {
                upload.Archive = archive;
                upload.UploadedFiles =
                [
                    CreateUploadedFileOfArchiveFile(secondArchiveFile, OnlineState.Offline),
                ];
            }
        );
        var uploadingUpload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(1),
            uploadedAt: null,
            UploadState.Uploading,
            OnlineState.Unknown,
            upload =>
            {
                upload.Archive = archive;
                upload.UploadedFiles =
                [
                    CreateUploadedFileOfArchiveFile(firstArchiveFile, OnlineState.Online),
                ];
            }
        );
        var pendingUploadWithoutArchive = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(2),
            uploadedAt: null,
            UploadState.Pending,
            OnlineState.Unknown
        );
        var cancellationRequestedUpload = await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(3),
            uploadedAt: null,
            UploadState.CancellationRequested,
            OnlineState.Unknown,
            upload => upload.Archive = archive
        );
        await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(4),
            uploadedAt: null,
            UploadState.WaitingForArchive,
            OnlineState.Unknown
        );
        await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(5),
            uploadedAt: null,
            UploadState.Failed,
            OnlineState.Unknown,
            upload => upload.Archive = archive
        );
        await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight.AddSeconds(6),
            uploadedAt: null,
            UploadState.Canceled,
            OnlineState.Unknown,
            upload => upload.Archive = archive
        );
        DbContext.ChangeTracker.Clear();

        return new RunningUploads(
            release.Id,
            uploadingUpload,
            pendingUploadWithoutArchive,
            cancellationRequestedUpload
        );
    }

    private static UploadedFile CreateUploadedFileOfVideoFile(
        string videoFileRelativePath,
        OnlineState onlineState
    )
    {
        return new UploadedFile
        {
            VideoFileRelativePath = videoFileRelativePath,
            HosterFileLink = $"https://video.test/{Guid.NewGuid()}",
            OnlineState = onlineState,
            CreatedAt = Midnight,
        };
    }

    private static UploadedFile CreateUploadedFileOfArchiveFile(
        ArchiveFile archiveFile,
        OnlineState onlineState
    )
    {
        return new UploadedFile
        {
            ArchiveFile = archiveFile,
            HosterFileLink = $"https://hoster.test/{archiveFile.FullFileName}",
            OnlineState = onlineState,
            CreatedAt = Midnight,
        };
    }

    private async Task<SearchUploads> AddSearchUploadsAsync()
    {
        var firstHoster = CreateHosterRegistration("First hoster");
        var secondHoster = CreateHosterRegistration("Second hoster");
        var firstRelease = CreateRelease("Bearcat.First.2026-GRP");
        var secondRelease = CreateRelease("Bearcat.Second.2026-GRP");
        var firstArchiveConfig = CreateArchiveConfig(firstRelease);
        var secondArchiveConfig = CreateArchiveConfig(secondRelease);
        var firstReleaseFirstHosterConfig = CreateUploadConfig(
            firstRelease,
            firstArchiveConfig,
            firstHoster,
            "First release upload"
        );
        var firstReleaseSecondHosterConfig = CreateUploadConfig(
            firstRelease,
            firstArchiveConfig,
            secondHoster,
            "First release mirror upload"
        );
        var secondReleaseConfig = CreateUploadConfig(
            secondRelease,
            secondArchiveConfig,
            secondHoster,
            "Second release upload"
        );
        var secondArchive = new Archive
        {
            ArchiveConfig = secondArchiveConfig,
            ArchiveFolderPath = "/tmp/archives/second",
            CreatedAt = Midnight,
            ArchiveState = ArchiveState.Created,
            ArchiveFileSizeMb = 100,
        };

        DbContext.AddRange(
            firstReleaseFirstHosterConfig,
            firstReleaseSecondHosterConfig,
            secondReleaseConfig,
            secondArchive
        );
        await DbContext.SaveChangesAsync();

        var uploadedBeforeMidnight = await AddUploadAsync(
            firstReleaseFirstHosterConfig,
            createdAt: Midnight.AddMilliseconds(-100),
            uploadedAt: Midnight.AddTicks(-1000),
            UploadState.Completed,
            OnlineState.Online
        );
        var uploadedAtMidnight = await AddUploadAsync(
            firstReleaseFirstHosterConfig,
            createdAt: Midnight,
            uploadedAt: Midnight,
            UploadState.Completed,
            OnlineState.Online
        );
        var offlineUpload = await AddUploadAsync(
            secondReleaseConfig,
            createdAt: Midnight.AddTicks(1000),
            uploadedAt: Midnight.AddMilliseconds(500),
            UploadState.Completed,
            OnlineState.Offline,
            upload =>
            {
                upload.Archive = secondArchive;
                upload.NotFullyOnlineSince = Midnight.AddHours(1).AddMilliseconds(250);
                upload.FullyOfflineSince = Midnight.AddHours(2).AddMilliseconds(750);
                upload.ErrorMessages = ["File offline", "Check of Façade.rar timed out"];
                upload.UploadedFiles =
                [
                    CreateUploadedFile(secondArchive, "archive.part1.rar"),
                    CreateUploadedFile(secondArchive, "ÜBERSICHT.part2.rar"),
                ];
            }
        );
        var uploadedJustAfterMidnight = await AddUploadAsync(
            firstReleaseFirstHosterConfig,
            createdAt: Midnight.AddMilliseconds(250),
            uploadedAt: Midnight.AddTicks(1000),
            UploadState.Completed,
            OnlineState.Online
        );
        var pendingUpload = await AddUploadAsync(
            secondReleaseConfig,
            createdAt: Midnight.AddSeconds(1),
            uploadedAt: null,
            UploadState.Pending,
            OnlineState.Unknown
        );
        var latestUploadOfSecondHoster = await AddUploadAsync(
            firstReleaseSecondHosterConfig,
            createdAt: Midnight.AddSeconds(2),
            uploadedAt: Midnight.AddSeconds(1),
            UploadState.Completed,
            OnlineState.Online
        );
        DbContext.ChangeTracker.Clear();

        return new SearchUploads(
            firstRelease.Id,
            secondRelease.Id,
            firstRelease.ReleaseGroupId,
            secondRelease.ReleaseGroupId,
            secondArchive.Id,
            firstHoster.Id,
            secondHoster.Id,
            uploadedBeforeMidnight,
            uploadedAtMidnight,
            offlineUpload,
            uploadedJustAfterMidnight,
            pendingUpload,
            latestUploadOfSecondHoster
        );
    }

    private async Task<Upload> AddUploadOnOtherHosterRegistrationThanItsUploadConfigAsync()
    {
        var release = CreateRelease("Bearcat.Moved.2026-GRP");
        var uploadConfig = CreateUploadConfig(
            release,
            CreateArchiveConfig(release),
            CreateHosterRegistration("Configured hoster"),
            "Moved upload"
        );
        var hosterRegistrationOfUpload = CreateHosterRegistration("Holding hoster");

        return await AddUploadAsync(
            uploadConfig,
            createdAt: Midnight,
            uploadedAt: null,
            uploadState: UploadState.Pending,
            onlineState: OnlineState.Unknown,
            configure: upload => upload.HosterRegistration = hosterRegistrationOfUpload
        );
    }

    private async Task<Upload> AddUploadAsync(
        UploadConfig uploadConfig,
        DateTime createdAt,
        DateTime? uploadedAt,
        UploadState uploadState,
        OnlineState onlineState,
        Action<Upload>? configure = null
    )
    {
        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = uploadConfig.HosterRegistration,
            CreatedAt = createdAt,
            UploadedAt = uploadedAt,
            UploadState = uploadState,
            OnlineState = onlineState,
            UploadedFiles = [],
            ErrorMessages = [],
        };
        configure?.Invoke(upload);

        DbContext.Uploads.Add(upload);
        await DbContext.SaveChangesAsync();

        return upload;
    }

    private static UploadedFile CreateUploadedFile(Archive archive, string fileName)
    {
        return new UploadedFile
        {
            ArchiveFile = new ArchiveFile { Archive = archive, FullFileName = fileName },
            HosterFileLink = $"https://hoster.test/{fileName}",
            OnlineState = OnlineState.Offline,
            CreatedAt = Midnight,
        };
    }

    private static HosterRegistration CreateHosterRegistration(string name)
    {
        return new HosterRegistration
        {
            Name = name,
            SerializedConfig = "{}",
            HosterClassName = "TestHoster",
            IsActive = true,
        };
    }

    private static Release CreateRelease(string name)
    {
        return new Release
        {
            Name = name,
            CreatedAt = Midnight,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroup = new ReleaseGroup
            {
                Name = $"{name} group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
        };
    }

    private static ArchiveConfig CreateArchiveConfig(Release release)
    {
        return new ArchiveConfig
        {
            Release = release,
            Name = $"{release.Name} archive",
            ArchiveFilesBasePath = "/tmp/archives",
            ArchiverName = "RarArchiver",
            ArchiveFileSizeMb = 100,
        };
    }

    private static UploadConfig CreateUploadConfig(
        Release release,
        ArchiveConfig archiveConfig,
        HosterRegistration hosterRegistration,
        string name
    )
    {
        return new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            ArchiveConfig = archiveConfig,
            HosterRegistration = hosterRegistration,
            Name = name,
        };
    }

    private sealed record SearchUploads(
        int FirstReleaseId,
        int SecondReleaseId,
        int FirstReleaseGroupId,
        int SecondReleaseGroupId,
        int SecondArchiveId,
        int FirstHosterRegistrationId,
        int SecondHosterRegistrationId,
        Upload UploadedBeforeMidnight,
        Upload UploadedAtMidnight,
        Upload OfflineUpload,
        Upload UploadedJustAfterMidnight,
        Upload PendingUpload,
        Upload LatestUploadOfSecondHoster
    );

    private sealed record RunningUploads(
        int ReleaseId,
        Upload UploadingUpload,
        Upload PendingUploadWithoutArchive,
        Upload CancellationRequestedUpload
    );
}
