using Bearcat.Abstractions.Proxies;
using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.Infrastructure.IntegrationTest.Database.MaterializedValues;
using Bearcat.Infrastructure.Security;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class UploadFilesRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private UploadFilesRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        repository = new UploadFilesRepository(DbContext, DbContext, NoOpSecretProtector.Instance);
    }

    [Test]
    public async Task GetUploadByIdAsync_UploadNotTracked_LoadsUploadFromDatabase()
    {
        // Arrange
        var upload = await AddUploadAsync(UploadState.Pending);

        // Act
        var result = await repository.GetUploadByIdAsync(upload.Id, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.Id.ShouldBe(upload.Id);
        result.UploadState.ShouldBe(UploadState.Pending);
    }

    [Test]
    public async Task GetUploadByIdAsync_TrackedUploadChangedInDatabase_ReloadsTrackedUpload()
    {
        // Arrange
        var upload = await AddUploadAsync(UploadState.Pending);
        var trackedUpload = (
            await repository.GetPendingUploadsAsync(new HashSet<int>(), CancellationToken.None)
        ).Single();
        await using (var otherContext = Database.CreateDbContext())
        {
            var storedUpload = await otherContext.Uploads.SingleAsync(u => u.Id == upload.Id);
            storedUpload.UploadState = UploadState.CancellationRequested;
            await otherContext.SaveChangesAsync();
        }

        // Act
        var result = await repository.GetUploadByIdAsync(upload.Id, CancellationToken.None);

        // Assert
        result.ShouldNotBeNull();
        result.ShouldBeSameAs(trackedUpload);
        result.UploadState.ShouldBe(UploadState.CancellationRequested);
    }

    [Test]
    public async Task GetUploadByIdAsync_TrackedUploadDeletedInDatabase_ReturnsNull()
    {
        // Arrange
        var upload = await AddUploadAsync(UploadState.Pending);
        await repository.GetPendingUploadsAsync(new HashSet<int>(), CancellationToken.None);
        await using (var otherContext = Database.CreateDbContext())
        {
            await otherContext.Uploads.Where(u => u.Id == upload.Id).ExecuteDeleteAsync();
        }

        // Act
        var result = await repository.GetUploadByIdAsync(upload.Id, CancellationToken.None);

        // Assert
        result.ShouldBeNull();
        DbContext.ChangeTracker.Entries<Upload>().ShouldNotContain(e => e.Entity.Id == upload.Id);
    }

    [Test]
    public async Task GetPendingUploadsAsync_HosterRegistrationOfUploadActiveButOfUploadConfigInactive_ReturnsUploadWithHosterRegistrationOfUpload()
    {
        // Arrange
        var upload = await AddUploadAsync(
            UploadState.Pending,
            hosterRegistrationOfUploadConfigIsActive: false,
            hosterRegistrationOfUpload: CreateHosterRegistration("Holding hoster", isActive: true)
        );

        // Act
        var result = await repository.GetPendingUploadsAsync(
            new HashSet<int>(),
            CancellationToken.None
        );

        // Assert
        var pendingUpload = result.ShouldHaveSingleItem();
        pendingUpload.Id.ShouldBe(upload.Id);
        pendingUpload.HosterRegistration!.Name.ShouldBe("Holding hoster");
    }

    [Test]
    public async Task GetPendingUploadsAsync_HosterRegistrationOfUploadInactiveButOfUploadConfigActive_ReturnsEmpty()
    {
        // Arrange
        await AddUploadAsync(
            UploadState.Pending,
            hosterRegistrationOfUploadConfigIsActive: true,
            hosterRegistrationOfUpload: CreateHosterRegistration("Holding hoster", isActive: false)
        );

        // Act
        var result = await repository.GetPendingUploadsAsync(
            new HashSet<int>(),
            CancellationToken.None
        );

        // Assert
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPendingUploadsAsync_UnassignedUploadOfHosterAccountPool_ReturnsUploadWithPoolMembersAndTheirHosterRegistrations()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        var firstMember = testData.AddHosterRegistration("First");
        var secondMember = testData.AddHosterRegistration("Second", isActive: false);
        var uploadConfig = testData.AddHosterAccountPoolUploadConfig(
            testData.AddRelease("Release"),
            testData.AddHosterAccountPool("Pool", firstMember, secondMember)
        );
        var upload = testData.AddUnassignedUpload(uploadConfig, UploadState.Pending);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPendingUploadsAsync(
            new HashSet<int>(),
            CancellationToken.None
        );

        // Assert
        var pendingUpload = result.ShouldHaveSingleItem();
        pendingUpload.Id.ShouldBe(upload.Id);
        pendingUpload.HosterRegistration.ShouldBeNull();
        pendingUpload
            .UploadConfig.HosterAccountPool!.Members.Select(member =>
                (
                    member.Priority,
                    member.HosterRegistration.Name,
                    member.HosterRegistration.IsActive
                )
            )
            .ShouldBe([(1, "First", true), (2, "Second", false)], ignoreOrder: true);
    }

    [Test]
    public async Task GetPendingUploadsAsync_UploadsAssignedToInactiveAccount_ReturnsOnlyHosterAccountPoolUploadWithoutUploadedFiles()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        var release = testData.AddRelease("Release");
        var inactiveAccount = testData.AddHosterRegistration("Inactive", isActive: false);
        var hosterAccountPoolUploadConfig = testData.AddHosterAccountPoolUploadConfig(
            release,
            testData.AddHosterAccountPool(
                "Pool",
                inactiveAccount,
                testData.AddHosterRegistration("Active")
            )
        );
        var poolUploadWithoutUploadedFiles = testData.AddUnassignedUpload(
            hosterAccountPoolUploadConfig,
            UploadState.Pending
        );
        poolUploadWithoutUploadedFiles.HosterRegistration = inactiveAccount;
        var poolUploadWithUploadedFile = testData.AddUnassignedUpload(
            hosterAccountPoolUploadConfig,
            UploadState.Pending
        );
        poolUploadWithUploadedFile.HosterRegistration = inactiveAccount;
        poolUploadWithUploadedFile.Archive = testData.AddArchive(
            hosterAccountPoolUploadConfig.ArchiveConfig!,
            archiveFileCount: 1
        );
        testData.AddUploadedFile(
            poolUploadWithUploadedFile,
            poolUploadWithUploadedFile.Archive.ArchiveFiles.Single(),
            checkedAt: null
        );
        var accountUploadConfig = testData.AddUploadConfig(release, inactiveAccount);
        testData.AddUnassignedUpload(accountUploadConfig, UploadState.Pending).HosterRegistration =
            inactiveAccount;
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPendingUploadsAsync(
            new HashSet<int>(),
            CancellationToken.None
        );

        // Assert
        result.ShouldHaveSingleItem().Id.ShouldBe(poolUploadWithoutUploadedFiles.Id);
    }

    [Test]
    public async Task HasUnresolvedNotificationForUploadAsync_OnlyResolvedOrOtherKindOrOtherUpload_ReturnsTrueOnlyForUnresolvedNotificationOfKindOnUpload()
    {
        // Arrange
        var uploadWithResolvedNotification = await AddUploadAsync(UploadState.Pending);
        var uploadWithUnresolvedNotification = await AddUploadAsync(UploadState.Pending);
        DbContext.Notifications.AddRange(
            CreateNotification(
                uploadWithResolvedNotification.Id,
                NotificationKind.HosterAccountPoolFull,
                resolvedAt: DateTime.UtcNow
            ),
            CreateNotification(
                uploadWithResolvedNotification.Id,
                NotificationKind.UploadFailed,
                resolvedAt: null
            ),
            CreateNotification(
                uploadWithUnresolvedNotification.Id,
                NotificationKind.HosterAccountPoolFull,
                resolvedAt: null
            )
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var resultForResolvedNotification =
            await repository.HasUnresolvedNotificationForUploadAsync(
                uploadWithResolvedNotification.Id,
                NotificationKind.HosterAccountPoolFull,
                CancellationToken.None
            );
        var resultForUnresolvedNotification =
            await repository.HasUnresolvedNotificationForUploadAsync(
                uploadWithUnresolvedNotification.Id,
                NotificationKind.HosterAccountPoolFull,
                CancellationToken.None
            );

        // Assert
        resultForResolvedNotification.ShouldBeFalse();
        resultForUnresolvedNotification.ShouldBeTrue();
    }

    [Test]
    public async Task GetReuploadIdsAsync_UploadsOfSeveralReleases_ReturnsOnlyUploadsCreatedAfterAnotherUploadOfTheSameReleaseWasFinished()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        var initialBatchCreatedAt = MaterializedValuesTestData.LocalNow;
        var releaseWithFinishedUpload = testData.AddRelease("Release with finished upload");
        var firstUploadConfig = testData.AddUploadConfig(
            releaseWithFinishedUpload,
            testData.AddHosterRegistration("First")
        );
        var secondUploadConfig = testData.AddUploadConfig(
            releaseWithFinishedUpload,
            testData.AddHosterRegistration("Second")
        );
        var finishedInitialUpload = testData.AddUnassignedUpload(
            firstUploadConfig,
            UploadState.Completed
        );
        finishedInitialUpload.UploadedAt = initialBatchCreatedAt.AddHours(2);
        var pendingInitialUpload = testData.AddUnassignedUpload(
            secondUploadConfig,
            UploadState.Pending
        );
        var reupload = testData.AddUnassignedUpload(firstUploadConfig, UploadState.Pending);
        reupload.CreatedAt = initialBatchCreatedAt.AddHours(3);
        var uploadOfOtherRelease = testData.AddUnassignedUpload(
            testData.AddUploadConfig(
                testData.AddRelease("Other release"),
                testData.AddHosterRegistration("Third")
            ),
            UploadState.Pending
        );
        uploadOfOtherRelease.CreatedAt = initialBatchCreatedAt.AddHours(3);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetReuploadIdsAsync(
            [pendingInitialUpload.Id, reupload.Id, uploadOfOtherRelease.Id],
            CancellationToken.None
        );

        // Assert
        result.ShouldBe([reupload.Id]);
    }

    [Test]
    public async Task GetReleaseDownloadCountByUploadIdAsync_UploadsOfSeveralReleases_SumsHighestFileDownloadCountOfEachUploadOfTheSameRelease()
    {
        // Arrange
        var testData = new MaterializedValuesTestData(DbContext);
        var release = testData.AddRelease("Release");
        var firstUploadConfig = testData.AddUploadConfig(
            release,
            testData.AddHosterRegistration("First")
        );
        var secondUploadConfig = testData.AddUploadConfig(
            release,
            testData.AddHosterRegistration("Second")
        );
        var multiPartUpload = AddUploadWithDownloadCounts(
            testData,
            firstUploadConfig,
            [5, 7, null]
        );
        AddUploadWithDownloadCounts(testData, secondUploadConfig, [4]);
        AddUploadWithDownloadCounts(testData, secondUploadConfig, [null, null]);
        var pendingReupload = testData.AddUnassignedUpload(firstUploadConfig, UploadState.Pending);
        var uploadOfOtherRelease = AddUploadWithDownloadCounts(
            testData,
            testData.AddUploadConfig(
                testData.AddRelease("Other release"),
                testData.AddHosterRegistration("Third")
            ),
            [100]
        );
        var uploadOfReleaseWithoutDownloadCounts = AddUploadWithDownloadCounts(
            testData,
            testData.AddUploadConfig(
                testData.AddRelease("Release without download counts"),
                testData.AddHosterRegistration("Fourth")
            ),
            [null]
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetReleaseDownloadCountByUploadIdAsync(
            [
                multiPartUpload.Id,
                pendingReupload.Id,
                uploadOfOtherRelease.Id,
                uploadOfReleaseWithoutDownloadCounts.Id,
            ],
            CancellationToken.None
        );

        // Assert
        result.Count.ShouldBe(4);
        result[multiPartUpload.Id].ShouldBe(11);
        result[pendingReupload.Id].ShouldBe(11);
        result[uploadOfOtherRelease.Id].ShouldBe(100);
        result[uploadOfReleaseWithoutDownloadCounts.Id].ShouldBe(0);
    }

    [Test]
    public async Task GetPrioritizedAtByUploadIdAsync_PrioritizedAndUnprioritizedUploads_ReturnsPrioritizedAtOfRequestedUploads()
    {
        // Arrange
        var prioritizedAt = new DateTime(2026, 11, 16, 10, 30, 0);
        var prioritizedUpload = await AddUploadAsync(UploadState.Uploading);
        var unprioritizedUpload = await AddUploadAsync(UploadState.Pending);
        var notRequestedUpload = await AddUploadAsync(UploadState.Pending);
        await DbContext
            .Uploads.Where(u => u.Id == prioritizedUpload.Id || u.Id == notRequestedUpload.Id)
            .ExecuteUpdateAsync(setters =>
                setters.SetProperty(u => u.PrioritizedAt, prioritizedAt)
            );

        // Act
        var result = await repository.GetPrioritizedAtByUploadIdAsync(
            [prioritizedUpload.Id, unprioritizedUpload.Id],
            CancellationToken.None
        );

        // Assert
        result.Count.ShouldBe(2);
        result[prioritizedUpload.Id].ShouldBe(prioritizedAt);
        result[unprioritizedUpload.Id].ShouldBeNull();
    }

    private static Upload AddUploadWithDownloadCounts(
        MaterializedValuesTestData testData,
        UploadConfig uploadConfig,
        IReadOnlyList<int?> downloadCounts
    )
    {
        var upload = testData.AddUpload(
            uploadConfig,
            OnlineState.Online,
            downloadCounts.Select(_ => (DateTime?)null).ToArray()
        );

        for (var index = 0; index < downloadCounts.Count; index++)
        {
            upload.UploadedFiles[index].DownloadCount = downloadCounts[index];
        }

        return upload;
    }

    private static Notification CreateNotification(
        int uploadId,
        NotificationKind kind,
        DateTime? resolvedAt
    )
    {
        return new Notification
        {
            UploadId = uploadId,
            NotificationKind = kind,
            NotificationSeverity = NotificationSeverity.Warning,
            Message = kind.ToString(),
            CreatedAt = DateTime.UtcNow,
            ResolvedAt = resolvedAt,
        };
    }

    private async Task<Upload> AddUploadAsync(
        UploadState uploadState,
        bool hosterRegistrationOfUploadConfigIsActive = true,
        HosterRegistration? hosterRegistrationOfUpload = null
    )
    {
        var releaseNumber = await DbContext.Releases.CountAsync() + 1;
        var release = new Release
        {
            Name = $"Bearcat.Release.{releaseNumber:000}-GRP",
            CreatedAt = DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/release",
            ReleaseGroup = new ReleaseGroup
            {
                Name = "Release group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
        };
        var archiveConfig = new ArchiveConfig
        {
            Release = release,
            Name = "Main archive",
            ArchiveFilesBasePath = "/tmp/archives",
            ArchiverName = "RarArchiver",
            ArchiveFileSizeMb = 100,
        };
        var hosterRegistration = new HosterRegistration
        {
            Name = "Hoster",
            SerializedConfig = "{}",
            HosterClassName = "TestHoster",
            IsActive = hosterRegistrationOfUploadConfigIsActive,
        };
        var upload = new Upload
        {
            UploadConfig = new UploadConfig
            {
                UploadSource = UploadSource.ArchiveFiles,
                Release = release,
                ArchiveConfig = archiveConfig,
                HosterRegistration = hosterRegistration,
                Name = "Default upload",
            },
            HosterRegistration = hosterRegistrationOfUpload ?? hosterRegistration,
            CreatedAt = DateTime.UtcNow,
            UploadState = uploadState,
            OnlineState = OnlineState.Unknown,
            UploadedFiles = [],
            ErrorMessages = [],
        };

        DbContext.Uploads.Add(upload);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        return upload;
    }

    private static HosterRegistration CreateHosterRegistration(string name, bool isActive)
    {
        return new HosterRegistration
        {
            Name = name,
            SerializedConfig = "{}",
            HosterClassName = "TestHoster",
            IsActive = isActive,
        };
    }
}
