using Bearcat.Abstractions.Archiver;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Moq;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseRead;

public class ReleaseReadRepositoryUploadTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime MidnightUtc = ReleaseReadRepositoryTestData.MidnightUtc;

    private ReleaseReadRepositoryTestData testData = null!;
    private ReleaseReadRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        testData = new ReleaseReadRepositoryTestData(DbContext);

        var archiverFactory = new Mock<IArchiverFactory>();
        archiverFactory
            .Setup(factory => factory.GetArchivers())
            .Returns([new ArchiverDto("RAR", "RarArchiver", ".rar")]);

        var linkCrypterFactory = new Mock<ILinkCrypterFactory>();
        linkCrypterFactory
            .Setup(factory => factory.GetLinkCrypters())
            .Returns([
                new LinkCrypterDto("FileCrypt", "FileCrypt", [], true, true, false),
                new LinkCrypterDto("KeepLinks", "KeepLinks", [], false, true, true),
            ]);

        var hosterFactory = new Mock<IHosterFactory>();
        hosterFactory
            .Setup(factory => factory.GetByName(It.IsAny<string>()))
            .Returns(
                (string hosterClassName) =>
                    Mock.Of<IHoster>(hoster => hoster.Name == $"{hosterClassName} display name")
            );

        repository = new ReleaseReadRepository(
            ReadDbContext,
            archiverFactory.Object,
            linkCrypterFactory.Object,
            hosterFactory.Object
        );
    }

    [Test]
    public async Task UploadExistsAsync_UploadOfReleaseAndUploadOfOtherRelease_ReturnsTrueOnlyForOwnUpload()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Own.2026-GRP");
        var ownUpload = testData.AddUpload(
            testData.AddUploadConfig(release, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        var otherUpload = testData.AddUpload(
            testData.AddUploadConfig(otherRelease, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        await DbContext.SaveChangesAsync();

        // Act
        var ownUploadExists = await repository.UploadExistsAsync(
            release.Id,
            ownUpload.Id,
            CancellationToken.None
        );
        var otherUploadExists = await repository.UploadExistsAsync(
            release.Id,
            otherUpload.Id,
            CancellationToken.None
        );

        // Assert
        ownUploadExists.ShouldBeTrue();
        otherUploadExists.ShouldBeFalse();
    }

    [Test]
    public async Task SearchUploadLinksAsync_OnlineStateFilter_ReturnsMatchingLinksOrderedByFileName()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Links.2026-GRP");
        var uploadConfig = testData.AddUploadConfig(release, "Upload");
        var upload = testData.AddUpload(uploadConfig, MidnightUtc, MidnightUtc);
        testData.AddUploadedFile(
            upload,
            "bearcat.part03.rar",
            "https://hoster.example/part03",
            OnlineState.Offline
        );
        var secondPart = testData.AddUploadedFile(
            upload,
            "bearcat.part02.rar",
            "https://hoster.example/part02"
        );
        secondPart.ErrorMessages = ["Slow response"];
        var firstPart = testData.AddUploadedFile(
            upload,
            "bearcat.part01.rar",
            "https://hoster.example/part01"
        );
        firstPart.CheckedAt = MidnightUtc.AddHours(5).AddMilliseconds(375);
        firstPart.DownloadCount = 42;
        var otherUpload = testData.AddUpload(uploadConfig, MidnightUtc, MidnightUtc);
        testData.AddUploadedFile(otherUpload, "bearcat.part00.rar", "https://hoster.example/other");
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadLinksAsync(
            new ReleaseUploadLinkSearchQuery(release.Id, upload.Id, OnlineState.Online),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(2);
        result
            .Items.Select(link => link.FileName)
            .ShouldBe(["bearcat.part01.rar", "bearcat.part02.rar"]);

        var first = result.Items[0];
        first.HosterFileLink.ShouldBe("https://hoster.example/part01");
        first.OnlineState.ShouldBe(OnlineState.Online);
        first.CheckedAt.ShouldBe(MidnightUtc.AddHours(5).AddMilliseconds(375));
        first.DownloadCount.ShouldBe(42);
        first.ErrorMessages.ShouldBeEmpty();

        var second = result.Items[1];
        second.CheckedAt.ShouldBeNull();
        second.DownloadCount.ShouldBeNull();
        second.ErrorMessages.ShouldBe(["Slow response"]);
    }

    [Test]
    public async Task SearchUploadLinksAsync_SecondPageWithoutOnlineState_ReturnsRemainingLinks()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Paging.2026-GRP");
        var upload = testData.AddUpload(
            testData.AddUploadConfig(release, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        foreach (var part in new[] { 4, 7, 1, 6, 3, 2, 5 })
        {
            testData.AddUploadedFile(
                upload,
                $"bearcat.part0{part}.rar",
                $"https://hoster.example/part0{part}",
                part % 2 == 0 ? OnlineState.Offline : OnlineState.Online
            );
        }

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadLinksAsync(
            new ReleaseUploadLinkSearchQuery(release.Id, upload.Id, PageIndex: 1, PageSize: 5),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(7);
        result
            .Items.Select(link => link.FileName)
            .ShouldBe(["bearcat.part06.rar", "bearcat.part07.rar"]);
    }

    [Test]
    public async Task SearchUploadLinksAsync_VideoUploadedFiles_ReturnsVideoFileRelativePathsAsFileNamesOrderedByPath()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Video.2026-GRP");
        var upload = testData.AddUpload(
            testData.AddVideoUploadConfig(release, "Video"),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddVideoUploadedFile(
            upload,
            "Bearcat.Video.2026-GRP/sample/bearcat-sample.mkv",
            "https://video.example/sample"
        );
        testData.AddVideoUploadedFile(
            upload,
            "Bearcat.Video.2026-GRP/bearcat.mkv",
            "https://video.example/main"
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadLinksAsync(
            new ReleaseUploadLinkSearchQuery(release.Id, upload.Id),
            CancellationToken.None
        );

        // Assert
        result
            .Items.Select(link => (link.FileName, link.HosterFileLink))
            .ShouldBe([
                ("Bearcat.Video.2026-GRP/bearcat.mkv", "https://video.example/main"),
                (
                    "Bearcat.Video.2026-GRP/sample/bearcat-sample.mkv",
                    "https://video.example/sample"
                ),
            ]);
    }

    [Test]
    public async Task GetUploadContainerLinksAsync_ReleaseAndCollectionContainers_ReturnsBothOrderedByRegistrationNameAndCreatedAt()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Containers.2026-GRP");
        var uploadConfig = testData.AddUploadConfig(release, "Upload");
        var upload = testData.AddUpload(uploadConfig, MidnightUtc, MidnightUtc);
        var otherUpload = testData.AddUpload(uploadConfig, MidnightUtc, MidnightUtc);
        var fileCryptRegistration = testData.AddLinkCrypterRegistration("Crypter B", "FileCrypt");
        var keepLinksRegistration = testData.AddLinkCrypterRegistration("Crypter A", "KeepLinks");

        var laterReleaseContainer = testData.AddReleaseContainer(
            upload,
            fileCryptRegistration,
            "https://crypter.example/later",
            MidnightUtc.AddHours(1)
        );
        var earlierReleaseContainer = testData.AddReleaseContainer(
            upload,
            fileCryptRegistration,
            "https://crypter.example/earlier",
            MidnightUtc.AddMilliseconds(500)
        );
        earlierReleaseContainer.StatusImageId = "status-earlier";
        earlierReleaseContainer.EnableCaptcha = false;
        earlierReleaseContainer.State = LinkCrypterContainerState.CreationFailed;
        earlierReleaseContainer.Errors = ["Captcha required"];
        testData.AddReleaseContainer(
            otherUpload,
            keepLinksRegistration,
            "https://crypter.example/other-upload",
            MidnightUtc
        );
        var collectionContainer = testData.AddCollectionContainer(
            [upload, otherUpload],
            keepLinksRegistration,
            "https://crypter.example/collection",
            MidnightUtc.AddDays(1)
        );
        collectionContainer.EnableClickAndLoad = false;
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUploadContainerLinksAsync(
            release.Id,
            upload.Id,
            CancellationToken.None
        );

        // Assert
        result
            .Select(container => container.Id)
            .ShouldBe([
                collectionContainer.Id,
                earlierReleaseContainer.Id,
                laterReleaseContainer.Id,
            ]);

        var collection = result[0];
        collection.LinkCrypterRegistrationName.ShouldBe("Crypter A");
        collection.LinkCrypterClassName.ShouldBe("KeepLinks");
        collection.ContainerUrl.ShouldBe("https://crypter.example/collection");
        collection.Scope.ShouldBe(LinkCrypterContainerScope.ReleaseCollection);
        collection.CreatedAt.ShouldBe(MidnightUtc.AddDays(1));
        collection.EnableCaptcha.ShouldBeTrue();
        collection.EnableClickAndLoad.ShouldBeFalse();
        collection.SupportsCaptcha.ShouldBeFalse();
        collection.SupportsClickAndLoad.ShouldBeTrue();

        var earlier = result[1];
        earlier.LinkCrypterRegistrationName.ShouldBe("Crypter B");
        earlier.Scope.ShouldBe(LinkCrypterContainerScope.Release);
        earlier.State.ShouldBe(LinkCrypterContainerState.CreationFailed);
        earlier.StatusImageId.ShouldBe("status-earlier");
        earlier.CreatedAt.ShouldBe(MidnightUtc.AddMilliseconds(500));
        earlier.EnableCaptcha.ShouldBeFalse();
        earlier.EnableContainerDownload.ShouldBeTrue();
        earlier.SupportsCaptcha.ShouldBeTrue();
        earlier.SupportsContainerDownload.ShouldBeTrue();
        earlier.SupportsClickAndLoad.ShouldBeFalse();
        earlier.Errors.ShouldBe(["Captcha required"]);

        result[2].ContainerUrl.ShouldBe("https://crypter.example/later");
    }

    [Test]
    public async Task SearchUploadsAsync_UploadConfigIdFilter_ReturnsUploadsOfThatConfigOrderedByLatestTimestamp()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Uploads.2026-GRP");
        var searchedConfig = testData.AddUploadConfig(release, "Searched");
        var uploadedLater = testData.AddUpload(
            searchedConfig,
            MidnightUtc,
            MidnightUtc.AddHours(3).AddMilliseconds(1)
        );
        var pendingUpload = testData.AddUpload(
            searchedConfig,
            MidnightUtc.AddHours(3),
            null,
            UploadState.Pending,
            OnlineState.Unknown
        );
        var uploadedEarlier = testData.AddUpload(
            searchedConfig,
            MidnightUtc.AddHours(1),
            MidnightUtc.AddHours(2)
        );
        testData.AddUpload(
            testData.AddUploadConfig(release, "Other"),
            MidnightUtc.AddDays(1),
            MidnightUtc.AddDays(1)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new ReleaseUploadSearchQuery(release.Id, searchedConfig.Id),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(3);
        result
            .Items.Select(upload => upload.UploadId)
            .ShouldBe([uploadedLater.Id, pendingUpload.Id, uploadedEarlier.Id]);
        result.Items.ShouldAllBe(upload => upload.UploadConfigName == "Searched");
        result.Items[0].UploadedAt.ShouldBe(MidnightUtc.AddHours(3).AddMilliseconds(1));
        result.Items[1].UploadedAt.ShouldBeNull();
    }

    [Test]
    public async Task SearchUploadsAsync_UploadWithReleaseAndCollectionContainers_CountsLinksAndBothContainers()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Counts.2026-GRP");
        var upload = testData.AddUpload(
            testData.AddUploadConfig(release, "Upload"),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddUploadedFile(upload, "bearcat.part01.rar", "https://hoster.example/part01");
        testData.AddUploadedFile(upload, "bearcat.part02.rar", "https://hoster.example/part02");
        var linkCrypterRegistration = testData.AddLinkCrypterRegistration("Crypter");
        testData.AddReleaseContainer(
            upload,
            linkCrypterRegistration,
            "https://crypter.example/release",
            MidnightUtc
        );
        testData.AddCollectionContainer(
            [upload],
            linkCrypterRegistration,
            "https://crypter.example/collection",
            MidnightUtc
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new ReleaseUploadSearchQuery(release.Id),
            CancellationToken.None
        );

        // Assert
        var item = result.Items.ShouldHaveSingleItem();
        item.LinkCount.ShouldBe(2);
        item.ContainerCount.ShouldBe(2);
    }

    [Test]
    public async Task SearchUploadsAsync_OfflineAndFailedUploads_AllowsReuploadOnlyWithoutBlockingSiblingUpload()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Reupload.2026-GRP");
        var singleOfflineUpload = testData.AddUpload(
            testData.AddUploadConfig(release, "Single offline"),
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );

        var blockedByPendingConfig = testData.AddUploadConfig(release, "Blocked by pending");
        var offlineBlockedByPending = testData.AddUpload(
            blockedByPendingConfig,
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.PartiallyOnline
        );
        var pendingUpload = testData.AddUpload(
            blockedByPendingConfig,
            MidnightUtc.AddHours(1),
            null,
            UploadState.Pending,
            OnlineState.Unknown
        );

        var blockedByOnlineConfig = testData.AddUploadConfig(release, "Blocked by online");
        var failedBlockedByOnline = testData.AddUpload(
            blockedByOnlineConfig,
            MidnightUtc.AddHours(1),
            null,
            UploadState.Failed,
            OnlineState.Unknown
        );
        var onlineUpload = testData.AddUpload(blockedByOnlineConfig, MidnightUtc, MidnightUtc);

        var notBlockedConfig = testData.AddUploadConfig(release, "Not blocked");
        var canceledUpload = testData.AddUpload(
            notBlockedConfig,
            MidnightUtc.AddHours(1),
            null,
            UploadState.Canceled,
            OnlineState.Unknown
        );
        var offlineNextToCanceled = testData.AddUpload(
            notBlockedConfig,
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );

        var olderFailedConfig = testData.AddUploadConfig(release, "Older failed");
        var olderFailedUpload = testData.AddUpload(
            olderFailedConfig,
            MidnightUtc,
            null,
            UploadState.Failed,
            OnlineState.Unknown
        );
        await DbContext.SaveChangesAsync();
        var offlineNextToOlderFailed = testData.AddUpload(
            olderFailedConfig,
            MidnightUtc.AddHours(1),
            MidnightUtc.AddHours(1),
            onlineState: OnlineState.Offline
        );
        await DbContext.SaveChangesAsync();

        var newerFailedConfig = testData.AddUploadConfig(release, "Newer failed");
        var offlineBlockedByNewerFailed = testData.AddUpload(
            newerFailedConfig,
            MidnightUtc,
            MidnightUtc,
            onlineState: OnlineState.Offline
        );
        await DbContext.SaveChangesAsync();
        var newerFailedUpload = testData.AddUpload(
            newerFailedConfig,
            MidnightUtc.AddHours(1),
            null,
            UploadState.Failed,
            OnlineState.Unknown
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new ReleaseUploadSearchQuery(release.Id, PageSize: 20),
            CancellationToken.None
        );

        // Assert
        result.TotalCount.ShouldBe(11);
        var canCreateReuploadById = result.Items.ToDictionary(
            upload => upload.UploadId,
            upload => upload.CanCreateReupload
        );
        canCreateReuploadById[singleOfflineUpload.Id].ShouldBeTrue();
        canCreateReuploadById[offlineBlockedByPending.Id].ShouldBeFalse();
        canCreateReuploadById[pendingUpload.Id].ShouldBeFalse();
        canCreateReuploadById[failedBlockedByOnline.Id].ShouldBeFalse();
        canCreateReuploadById[onlineUpload.Id].ShouldBeFalse();
        canCreateReuploadById[canceledUpload.Id].ShouldBeTrue();
        canCreateReuploadById[offlineNextToCanceled.Id].ShouldBeTrue();
        canCreateReuploadById[olderFailedUpload.Id].ShouldBeTrue();
        canCreateReuploadById[offlineNextToOlderFailed.Id].ShouldBeTrue();
        canCreateReuploadById[offlineBlockedByNewerFailed.Id].ShouldBeFalse();
        canCreateReuploadById[newerFailedUpload.Id].ShouldBeTrue();
    }

    [Test]
    public async Task GetForumPostUploadsByReleaseIdAsync_LatestUploadWithFilesAndContainers_ReturnsLinksAndContainerPerLinkCrypter()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.ForumPost.2026-GRP");
        var archiveConfig = testData.AddArchiveConfig(
            release,
            "Archive",
            archivePassword: "archive-secret"
        );
        var releaseCrypterRegistration = testData.AddLinkCrypterRegistration("Crypter Release");
        var collectionCrypterRegistration = testData.AddLinkCrypterRegistration(
            "Crypter Collection",
            "KeepLinks"
        );

        var firstConfig = testData.AddUploadConfig(
            release,
            "Config A",
            testData.AddHosterRegistration("Hoster A"),
            archiveConfig
        );
        testData.AddUploadConfigLinkCrypter(
            firstConfig,
            releaseCrypterRegistration,
            password: "crypter-secret"
        );
        testData.AddUploadConfigLinkCrypter(
            firstConfig,
            collectionCrypterRegistration,
            LinkCrypterContainerScope.ReleaseCollection
        );
        var olderUpload = testData.AddUpload(firstConfig, MidnightUtc, MidnightUtc);
        testData.AddUploadedFile(
            olderUpload,
            "bearcat.old.part01.rar",
            "https://hoster.example/old"
        );
        testData.AddReleaseContainer(
            olderUpload,
            releaseCrypterRegistration,
            "https://crypter.example/old",
            MidnightUtc
        );
        var latestUpload = testData.AddUpload(
            firstConfig,
            MidnightUtc.AddHours(1),
            MidnightUtc.AddHours(1).AddMilliseconds(250)
        );
        testData.AddUploadedFile(
            latestUpload,
            "bearcat.part02.rar",
            "https://hoster.example/part02"
        );
        testData.AddUploadedFile(
            latestUpload,
            "bearcat.part01.rar",
            "https://hoster.example/part01"
        );
        var releaseContainer = testData.AddReleaseContainer(
            latestUpload,
            releaseCrypterRegistration,
            "https://crypter.example/release",
            MidnightUtc.AddHours(2)
        );
        releaseContainer.StatusImageId = "status-release";
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        var otherReleaseUpload = testData.AddUpload(
            testData.AddUploadConfig(otherRelease, "Config A"),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddCollectionContainer(
            [latestUpload, otherReleaseUpload],
            collectionCrypterRegistration,
            "https://crypter.example/collection",
            MidnightUtc.AddHours(3).AddMilliseconds(5)
        );

        var secondConfig = testData.AddUploadConfig(
            release,
            "Config B",
            testData.AddHosterRegistration("Hoster B"),
            archiveConfig
        );
        testData.AddUploadConfigLinkCrypter(secondConfig, releaseCrypterRegistration);
        await DbContext.SaveChangesAsync();

        // Act
        var uploadsByReleaseId = await repository.GetForumPostUploadsByReleaseIdAsync(
            [release.Id],
            CancellationToken.None
        );

        var result = uploadsByReleaseId[release.Id];

        // Assert
        result.Select(upload => upload.UploadConfigName).ShouldBe(["Config A", "Config B"]);

        var first = result[0];
        first.HosterName.ShouldBe("ExampleHoster display name");
        first.HosterRegistrationName.ShouldBe("Hoster A");
        first.ArchiveFormat.ShouldBe("RAR");
        first.ArchivePassword.ShouldBe("archive-secret");
        first.UploadedAt.ShouldBe(MidnightUtc.AddHours(1).AddMilliseconds(250));
        first.Links.ShouldBe(["https://hoster.example/part01", "https://hoster.example/part02"]);
        first.LinkCrypters.Count.ShouldBe(2);
        var releaseCrypter = first.LinkCrypters.Single(crypter =>
            crypter.Name == "Crypter Release"
        );
        releaseCrypter.Password.ShouldBe("crypter-secret");
        releaseCrypter.ContainerUrl.ShouldBe("https://crypter.example/release");
        releaseCrypter.StatusImageId.ShouldBe("status-release");
        releaseCrypter.CreatedAt.ShouldBe(MidnightUtc.AddHours(2));
        var collectionCrypter = first.LinkCrypters.Single(crypter =>
            crypter.Name == "Crypter Collection"
        );
        collectionCrypter.Password.ShouldBeNull();
        collectionCrypter.ContainerUrl.ShouldBe("https://crypter.example/collection");
        collectionCrypter.CreatedAt.ShouldBe(MidnightUtc.AddHours(3).AddMilliseconds(5));

        var second = result[1];
        second.HosterName.ShouldBe("ExampleHoster display name");
        second.HosterRegistrationName.ShouldBeEmpty();
        second.UploadedAt.ShouldBeNull();
        second.Links.ShouldBeEmpty();
        var unusedCrypter = second.LinkCrypters.ShouldHaveSingleItem();
        unusedCrypter.Name.ShouldBe("Crypter Release");
        unusedCrypter.ContainerUrl.ShouldBeEmpty();
        unusedCrypter.StatusImageId.ShouldBeNull();
    }

    [Test]
    public async Task GetForumPostUploadsByReleaseIdAsync_AllHostersContainer_ReturnsSameContainerForEveryMemberUploadAndAsReleaseLinkCrypter()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.AllHosters.2026-GRP");
        var archiveConfig = testData.AddArchiveConfig(release, "Archive");
        var allHostersRegistration = testData.AddLinkCrypterRegistration("Crypter All");
        var releaseRegistration = testData.AddLinkCrypterRegistration("Crypter Release");
        var failedRegistration = testData.AddLinkCrypterRegistration("Crypter Failed");

        var firstConfig = testData.AddUploadConfig(
            release,
            "Config A",
            testData.AddHosterRegistration("Hoster A"),
            archiveConfig
        );
        testData.AddUploadConfigLinkCrypter(
            firstConfig,
            allHostersRegistration,
            LinkCrypterContainerScope.ReleaseAllHosters,
            password: "crypter-secret"
        );
        testData.AddUploadConfigLinkCrypter(firstConfig, releaseRegistration);
        var firstUpload = testData.AddUpload(firstConfig, MidnightUtc, MidnightUtc);
        testData.AddUploadedFile(firstUpload, "a.part01.rar", "https://hoster-a.example/1");
        testData.AddReleaseContainer(
            firstUpload,
            releaseRegistration,
            "https://crypter.example/release-a",
            MidnightUtc
        );

        var secondConfig = testData.AddUploadConfig(
            release,
            "Config B",
            testData.AddHosterRegistration("Hoster B"),
            archiveConfig
        );
        testData.AddUploadConfigLinkCrypter(
            secondConfig,
            allHostersRegistration,
            LinkCrypterContainerScope.ReleaseAllHosters,
            password: "crypter-secret"
        );
        var secondUpload = testData.AddUpload(secondConfig, MidnightUtc, MidnightUtc);
        testData.AddUploadedFile(secondUpload, "b.part01.rar", "https://hoster-b.example/1");

        var allHostersContainer = testData.AddAllHostersContainer(
            release,
            [firstUpload, secondUpload],
            allHostersRegistration,
            "https://crypter.example/all",
            MidnightUtc.AddHours(1)
        );
        allHostersContainer.Password = "crypter-secret";
        allHostersContainer.StatusImageId = "status-all";
        var failedContainer = testData.AddAllHostersContainer(
            release,
            [firstUpload],
            failedRegistration,
            string.Empty,
            MidnightUtc.AddHours(1)
        );
        failedContainer.State = LinkCrypterContainerState.CreationFailed;
        var otherRelease = testData.AddRelease("Bearcat.Other.2026-GRP");
        testData.AddAllHostersContainer(
            otherRelease,
            [],
            allHostersRegistration,
            "https://crypter.example/other",
            MidnightUtc
        );
        await DbContext.SaveChangesAsync();

        // Act
        var uploadsByReleaseId = await repository.GetForumPostUploadsByReleaseIdAsync(
            [release.Id],
            CancellationToken.None
        );

        var uploads = uploadsByReleaseId[release.Id];

        var linkCryptersByReleaseId =
            await repository.GetForumPostAllHostersLinkCryptersByReleaseIdAsync(
                [release.Id],
                CancellationToken.None
            );

        var releaseLinkCrypters = linkCryptersByReleaseId[release.Id];

        // Assert
        uploads.Select(upload => upload.UploadConfigName).ShouldBe(["Config A", "Config B"]);
        uploads[0]
            .LinkCrypters.Single(crypter => crypter.Name == "Crypter All")
            .ContainerUrl.ShouldBe("https://crypter.example/all");
        uploads[0]
            .LinkCrypters.Single(crypter => crypter.Name == "Crypter Release")
            .ContainerUrl.ShouldBe("https://crypter.example/release-a");
        uploads[1]
            .LinkCrypters.ShouldHaveSingleItem()
            .ContainerUrl.ShouldBe("https://crypter.example/all");
        var releaseLinkCrypter = releaseLinkCrypters.ShouldHaveSingleItem();
        releaseLinkCrypter.Name.ShouldBe("Crypter All");
        releaseLinkCrypter.Password.ShouldBe("crypter-secret");
        releaseLinkCrypter.ContainerUrl.ShouldBe("https://crypter.example/all");
        releaseLinkCrypter.StatusImageId.ShouldBe("status-all");
        releaseLinkCrypter.CreatedAt.ShouldBe(MidnightUtc.AddHours(1));
    }

    [Test]
    public async Task GetForumPostUploadsByReleaseIdAsync_VideoUploadConfigWithoutArchiveConfig_ReturnsVideoFlagLinksAndEmbedLinksWithoutArchiveFormatAndPassword()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.VideoForumPost.2026-GRP");
        var videoConfig = testData.AddVideoUploadConfig(
            release,
            "Video",
            testData.AddHosterRegistration("Video Hoster")
        );
        var upload = testData.AddUpload(videoConfig, MidnightUtc, MidnightUtc.AddMinutes(5));
        testData.AddVideoUploadedFile(
            upload,
            "Bearcat.VideoForumPost.2026-GRP/sample.mkv",
            "https://video.example/sample",
            "https://video.example/embed/sample"
        );
        testData.AddVideoUploadedFile(
            upload,
            "Bearcat.VideoForumPost.2026-GRP/main.mkv",
            "https://video.example/main",
            "https://video.example/embed/main"
        );
        await DbContext.SaveChangesAsync();

        // Act
        var uploadsByReleaseId = await repository.GetForumPostUploadsByReleaseIdAsync(
            [release.Id],
            CancellationToken.None
        );

        var result = uploadsByReleaseId[release.Id];

        // Assert
        var videoUpload = result.ShouldHaveSingleItem();
        videoUpload.UploadConfigName.ShouldBe("Video");
        videoUpload.HosterName.ShouldBe("ExampleHoster display name");
        videoUpload.HosterRegistrationName.ShouldBe("Video Hoster");
        videoUpload.ArchiveFormat.ShouldBeNull();
        videoUpload.ArchivePassword.ShouldBeNull();
        videoUpload.UploadedAt.ShouldBe(MidnightUtc.AddMinutes(5));
        videoUpload.Links.ShouldBe(["https://video.example/main", "https://video.example/sample"]);
        videoUpload.IsVideoUpload.ShouldBeTrue();
        videoUpload.EmbedLinks.ShouldBe([
            "https://video.example/embed/main",
            "https://video.example/embed/sample",
        ]);
    }

    [Test]
    public async Task GetForumPostUploadsByReleaseIdAsync_UploadConfigRetargetedAfterLatestUpload_ReturnsHosterOfLatestUpload()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.Retargeted.2026-GRP");
        var oldRegistration = testData.AddHosterRegistration("Old account");
        oldRegistration.HosterClassName = "OldHoster";
        var newRegistration = testData.AddHosterRegistration("New account");
        newRegistration.HosterClassName = "NewHoster";
        var uploadConfig = testData.AddUploadConfig(release, "Upload", newRegistration);
        testData.AddUpload(uploadConfig, MidnightUtc, MidnightUtc).HosterRegistration =
            oldRegistration;
        await DbContext.SaveChangesAsync();

        // Act
        var uploadsByReleaseId = await repository.GetForumPostUploadsByReleaseIdAsync(
            [release.Id],
            CancellationToken.None
        );

        var result = uploadsByReleaseId[release.Id];

        // Assert
        var upload = result.ShouldHaveSingleItem();
        upload.HosterName.ShouldBe("OldHoster display name");
        upload.HosterRegistrationName.ShouldBe("Old account");
    }

    [Test]
    public async Task GetPostQueueAsync_VideoUploadConfig_GroupsLinksUnderUploadConfigName()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.VideoPostQueue.2026-GRP");
        var upload = testData.AddUpload(
            testData.AddVideoUploadConfig(
                release,
                "Video",
                testData.AddHosterRegistration("Video Hoster")
            ),
            MidnightUtc,
            MidnightUtc
        );
        testData.AddVideoUploadedFile(
            upload,
            "Bearcat.VideoPostQueue.2026-GRP/main.mkv",
            "https://video.example/main"
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        var item = result.ShouldHaveSingleItem();
        var group = item.UploadGroups.ShouldHaveSingleItem();
        group.GroupName.ShouldBe("Video");
        group.IsVideoUploadGroup.ShouldBeTrue();
        group
            .Hosters.Select(hoster => (hoster.HosterAccountOrPoolName, hoster.LinkCount))
            .ShouldBe([("Video Hoster", 1)]);
    }

    [Test]
    public async Task GetPostQueueAsync_LatestUploadsWithReleaseContainers_CountsContainersPerRegistration()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.PostQueue.2026-GRP");
        var archiveConfig = testData.AddArchiveConfig(release, "Archive");
        var sharedCrypterRegistration = testData.AddLinkCrypterRegistration("Crypter A");
        var singleCrypterRegistration = testData.AddLinkCrypterRegistration("Crypter B");

        var firstConfig = testData.AddUploadConfig(
            release,
            "Config A",
            testData.AddHosterRegistration("Hoster A"),
            archiveConfig
        );
        var firstConfigSharedCrypter = testData.AddUploadConfigLinkCrypter(
            firstConfig,
            sharedCrypterRegistration
        );
        var firstConfigSingleCrypter = testData.AddUploadConfigLinkCrypter(
            firstConfig,
            singleCrypterRegistration
        );
        var olderUpload = testData.AddUpload(firstConfig, MidnightUtc, MidnightUtc);
        testData.AddReleaseContainer(
            olderUpload,
            sharedCrypterRegistration,
            "https://crypter.example/old",
            MidnightUtc,
            firstConfigSharedCrypter
        );
        var firstLatestUpload = testData.AddUpload(
            firstConfig,
            MidnightUtc.AddHours(1),
            MidnightUtc.AddHours(1).AddMilliseconds(500)
        );
        testData.AddUploadedFile(
            firstLatestUpload,
            "bearcat.a.part01.rar",
            "https://hoster.example/a1"
        );
        testData.AddUploadedFile(
            firstLatestUpload,
            "bearcat.a.part02.rar",
            "https://hoster.example/a2"
        );
        testData.AddReleaseContainer(
            firstLatestUpload,
            sharedCrypterRegistration,
            "https://crypter.example/a-shared",
            MidnightUtc.AddHours(2),
            firstConfigSharedCrypter
        );
        testData.AddReleaseContainer(
            firstLatestUpload,
            singleCrypterRegistration,
            "https://crypter.example/a-single",
            MidnightUtc.AddHours(2),
            firstConfigSingleCrypter
        );

        var secondConfig = testData.AddUploadConfig(
            release,
            "Config B",
            testData.AddHosterRegistration("Hoster B"),
            archiveConfig
        );
        var secondConfigSharedCrypter = testData.AddUploadConfigLinkCrypter(
            secondConfig,
            sharedCrypterRegistration
        );
        var secondLatestUpload = testData.AddUpload(
            secondConfig,
            MidnightUtc.AddMinutes(30),
            MidnightUtc.AddMinutes(30)
        );
        testData.AddUploadedFile(
            secondLatestUpload,
            "bearcat.b.part01.rar",
            "https://hoster.example/b1"
        );
        testData.AddReleaseContainer(
            secondLatestUpload,
            sharedCrypterRegistration,
            "https://crypter.example/b-shared",
            MidnightUtc.AddHours(2),
            secondConfigSharedCrypter
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        var item = result.ShouldHaveSingleItem();
        item.ReleaseId.ShouldBe(release.Id);
        item.LatestUploadedAt.ShouldBe(MidnightUtc.AddHours(1).AddMilliseconds(500));
        var archiveGroup = item.UploadGroups.ShouldHaveSingleItem();
        archiveGroup.GroupName.ShouldBe("Archive");
        archiveGroup
            .Hosters.Select(hoster => (hoster.HosterAccountOrPoolName, hoster.LinkCount))
            .ShouldBe([("Hoster A", 2), ("Hoster B", 1)]);
        item.Containers.Select(container =>
                (container.LinkCrypterRegistrationName, container.Count)
            )
            .ShouldBe([("Crypter A", 2), ("Crypter B", 1)]);
    }

    [Test]
    public async Task SearchUploadLinksAsync_OnlyWithErrors_ReturnsOnlyLinksThatHaveErrorMessages()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.LinkErrors.2026-GRP");
        var upload = testData.AddUpload(
            testData.AddUploadConfig(release, "Upload"),
            MidnightUtc,
            null
        );
        testData.AddUploadedFile(upload, "bearcat.part01.rar", "https://hoster.example/part01");
        var failedPart = testData.AddUploadedFile(
            upload,
            "bearcat.part02.rar",
            string.Empty,
            OnlineState.Unknown
        );
        failedPart.ErrorMessages = ["Timeout", "HTTP 503", "HTTP 503"];
        await DbContext.SaveChangesAsync();

        // Act
        var filtered = await repository.SearchUploadLinksAsync(
            new ReleaseUploadLinkSearchQuery(release.Id, upload.Id, OnlyWithErrors: true),
            CancellationToken.None
        );
        var errorCount = await repository.CountUploadLinksWithErrorsAsync(
            release.Id,
            upload.Id,
            cancellationToken: CancellationToken.None
        );

        // Assert
        errorCount.ShouldBe(1);
        filtered.TotalCount.ShouldBe(1);
        var link = filtered.Items.ShouldHaveSingleItem();
        link.FileName.ShouldBe("bearcat.part02.rar");
        link.ErrorMessages.ShouldBe(["Timeout", "HTTP 503", "HTTP 503"]);
    }

    [Test]
    public async Task SearchUploadsAsync_FailedFilesAndFailedContainer_ReturnsFileErrorSummaryAndFailedContainerCount()
    {
        // Arrange
        var release = testData.AddRelease("Bearcat.UploadErrors.2026-GRP");
        var uploadConfig = testData.AddUploadConfig(release, "Upload");
        var upload = testData.AddUpload(uploadConfig, MidnightUtc, null);
        upload.UploadState = UploadState.Failed;
        upload.OnlineState = OnlineState.PartiallyOnline;

        testData.AddUploadedFile(upload, "bearcat.part01.rar", "https://hoster.example/part01");
        var firstFailed = testData.AddUploadedFile(
            upload,
            "bearcat.part02.rar",
            string.Empty,
            OnlineState.Unknown
        );
        firstFailed.ErrorMessages = ["HTTP 503", "HTTP 503"];
        var secondFailed = testData.AddUploadedFile(
            upload,
            "bearcat.part03.rar",
            string.Empty,
            OnlineState.Unknown
        );
        secondFailed.ErrorMessages = ["Timeout", "HTTP 503"];

        var crypter = testData.AddLinkCrypterRegistration("Crypter", "FileCrypt");
        var failedContainer = testData.AddReleaseContainer(
            upload,
            crypter,
            string.Empty,
            MidnightUtc
        );
        failedContainer.State = LinkCrypterContainerState.CreationFailed;
        failedContainer.Errors = ["API offline"];
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.SearchUploadsAsync(
            new ReleaseUploadSearchQuery(release.Id, null, 0, 10),
            CancellationToken.None
        );

        // Assert
        var readModel = result.Items.ShouldHaveSingleItem();
        readModel.FailedContainerCount.ShouldBe(1);
        readModel.FileErrors.ShouldNotBeNull();
        readModel.FileErrors.FailedFileCount.ShouldBe(2);
        readModel
            .FileErrors.ErrorMessages.Select(error => (error.Message, error.FileCount))
            .ShouldBe([("HTTP 503", 2), ("Timeout", 1)]);
    }
}
