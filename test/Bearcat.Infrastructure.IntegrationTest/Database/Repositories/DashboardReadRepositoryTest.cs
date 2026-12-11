using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class DashboardReadRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private DashboardReadRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        var readDbContext = CreateDbContext();
        readDbContext.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        repository = new DashboardReadRepository(readDbContext);
    }

    [Test]
    public async Task GetUploadsPerDayAsync_NoFilter_GroupsUploadsByDayAndHoster()
    {
        // Arrange
        var alphaHoster = CreateHosterRegistration("Alpha");
        var betaHoster = CreateHosterRegistration("Beta");
        var release = AddRelease("Bearcat.Release.001");
        var alphaUploadConfig = AddUploadConfig(release, alphaHoster);
        var betaUploadConfig = AddUploadConfig(release, betaHoster);
        AddUpload(alphaUploadConfig, new DateTime(2026, 9, 3, 0, 0, 0, DateTimeKind.Utc));
        AddUpload(alphaUploadConfig, new DateTime(2026, 9, 3, 23, 59, 59, 999, DateTimeKind.Utc));
        AddUpload(alphaUploadConfig, new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc));
        AddUpload(betaUploadConfig, new DateTime(2026, 9, 3, 12, 30, 15, 250, DateTimeKind.Utc));
        AddUpload(betaUploadConfig, new DateTime(2026, 9, 5, 8, 0, 0, DateTimeKind.Utc));
        AddUpload(betaUploadConfig, uploadedAt: null, uploadState: UploadState.Pending);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUploadsPerDayAsync(
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new UploadDayReadModel(new DateOnly(2026, 9, 3), "Alpha", 2),
            new UploadDayReadModel(new DateOnly(2026, 9, 3), "Beta", 1),
            new UploadDayReadModel(new DateOnly(2026, 9, 4), "Alpha", 1),
            new UploadDayReadModel(new DateOnly(2026, 9, 5), "Beta", 1),
        ]);
    }

    [Test]
    public async Task GetUploadsPerDayAsync_FromAndToFilter_IncludesWholeBoundaryDaysOnly()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.001");
        var uploadConfig = AddUploadConfig(release, hoster);
        AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 3, 23, 59, 59, 999, DateTimeKind.Utc).AddTicks(9000)
        );
        AddUpload(uploadConfig, new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc));
        AddUpload(uploadConfig, new DateTime(2026, 9, 4, 18, 0, 0, 500, DateTimeKind.Utc));
        AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 5, 23, 59, 59, 999, DateTimeKind.Utc).AddTicks(9000)
        );
        AddUpload(uploadConfig, new DateTime(2026, 9, 6, 0, 0, 0, DateTimeKind.Utc));
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUploadsPerDayAsync(
            uploadedFrom: new DateOnly(2026, 9, 4),
            uploadedTo: new DateOnly(2026, 9, 5),
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new UploadDayReadModel(new DateOnly(2026, 9, 4), "Alpha", 2),
            new UploadDayReadModel(new DateOnly(2026, 9, 5), "Alpha", 1),
        ]);
    }

    [Test]
    public async Task GetUploadsPerDayAsync_OnlyFromFilter_ExcludesUploadsBeforeMidnightOfFromDay()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.001");
        var uploadConfig = AddUploadConfig(release, hoster);
        AddUpload(uploadConfig, new DateTime(2026, 9, 3, 23, 59, 59, 999, DateTimeKind.Utc));
        AddUpload(uploadConfig, new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc));
        AddUpload(uploadConfig, new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc));
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUploadsPerDayAsync(
            uploadedFrom: new DateOnly(2026, 9, 4),
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new UploadDayReadModel(new DateOnly(2026, 9, 4), "Alpha", 1),
            new UploadDayReadModel(new DateOnly(2026, 10, 1), "Alpha", 1),
        ]);
    }

    [Test]
    public async Task GetUploadsPerDayAsync_OnlyToFilter_IncludesUploadsUntilEndOfToDay()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.001");
        var uploadConfig = AddUploadConfig(release, hoster);
        AddUpload(uploadConfig, new DateTime(2026, 8, 30, 6, 0, 0, DateTimeKind.Utc));
        AddUpload(uploadConfig, new DateTime(2026, 9, 3, 23, 59, 59, 999, DateTimeKind.Utc));
        AddUpload(uploadConfig, new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc));
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUploadsPerDayAsync(
            uploadedTo: new DateOnly(2026, 9, 3),
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new UploadDayReadModel(new DateOnly(2026, 8, 30), "Alpha", 1),
            new UploadDayReadModel(new DateOnly(2026, 9, 3), "Alpha", 1),
        ]);
    }

    [Test]
    public async Task GetReleaseOnlineStateSummaryAsync_ReleasesWithDifferentUploadStates_CountsReleasesPerOnlineState()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        AddRelease("Bearcat.Release.Unknown");

        var onlineRelease = AddRelease("Bearcat.Release.Online");
        var onlineFirstUploadConfig = AddUploadConfig(onlineRelease, hoster);
        var onlineSecondUploadConfig = AddUploadConfig(onlineRelease, hoster);
        AddUpload(onlineFirstUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Online);
        AddUpload(onlineFirstUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Online);
        AddUpload(onlineSecondUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Online);

        var secondOnlineRelease = AddRelease("Bearcat.Release.Online.Second");
        var secondOnlineUploadConfig = AddUploadConfig(secondOnlineRelease, hoster);
        AddUpload(secondOnlineUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Offline);
        AddUpload(secondOnlineUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Online);

        var partiallyOnlineRelease = AddRelease("Bearcat.Release.Partially");
        var partiallyOnlineFirstUploadConfig = AddUploadConfig(partiallyOnlineRelease, hoster);
        var partiallyOnlineSecondUploadConfig = AddUploadConfig(partiallyOnlineRelease, hoster);
        AddUpload(
            partiallyOnlineFirstUploadConfig,
            DateTime.UtcNow,
            onlineState: OnlineState.Online
        );
        AddUpload(
            partiallyOnlineSecondUploadConfig,
            DateTime.UtcNow,
            onlineState: OnlineState.Offline
        );

        var offlineRelease = AddRelease("Bearcat.Release.Offline");
        var offlineUploadConfig = AddUploadConfig(offlineRelease, hoster);
        AddUploadConfig(offlineRelease, hoster);
        AddUpload(offlineUploadConfig, DateTime.UtcNow, onlineState: OnlineState.Offline);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetReleaseOnlineStateSummaryAsync(CancellationToken.None);

        // Assert
        result.TotalReleaseCount.ShouldBe(5);
        result.Counts.ShouldBe([
            new ReleaseOnlineStateCountReadModel(OnlineState.Unknown, 1),
            new ReleaseOnlineStateCountReadModel(OnlineState.Online, 2),
            new ReleaseOnlineStateCountReadModel(OnlineState.PartiallyOnline, 1),
            new ReleaseOnlineStateCountReadModel(OnlineState.Offline, 1),
        ]);
    }

    [Test]
    public async Task GetUploadVolumePerDayAsync_SumsBytesPerDayAndRespectsDateFilters()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.Volume");
        var uploadConfig = AddUploadConfig(release, hoster);

        var day1Upload1 = AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 3, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(day1Upload1, "https://example.test/1", sizeBytes: 1_000_000);
        AddUploadedFile(day1Upload1, "https://example.test/2", sizeBytes: 2_500_000);
        AddUploadedFile(day1Upload1, "https://example.test/null-size", sizeBytes: null);

        var day1Upload2 = AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 3, 23, 59, 59, DateTimeKind.Utc)
        );
        AddUploadedFile(day1Upload2, "https://example.test/3", sizeBytes: 500_000);

        var day2Upload = AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(day2Upload, "https://example.test/4", sizeBytes: 5_000_000_000L);

        var day3Upload = AddUpload(
            uploadConfig,
            new DateTime(2026, 9, 5, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(day3Upload, "https://example.test/5", sizeBytes: 750_000);

        var pendingUpload = AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Pending
        );
        AddUploadedFile(pendingUpload, "https://example.test/pending", sizeBytes: 9_999_999);

        await DbContext.SaveChangesAsync();

        // Act
        var allDays = await repository.GetUploadVolumePerDayAsync(
            cancellationToken: CancellationToken.None
        );
        var filteredDays = await repository.GetUploadVolumePerDayAsync(
            uploadedFrom: new DateOnly(2026, 9, 4),
            uploadedTo: new DateOnly(2026, 9, 4),
            cancellationToken: CancellationToken.None
        );

        // Assert
        allDays.ShouldBe([
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 3), 4_000_000L),
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 4), 5_000_000_000L),
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 5), 750_000L),
        ]);
        filteredDays.ShouldBe([
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 4), 5_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetUploadVolumePerDayAsync_EmptyDatabase_ReturnsEmptyList()
    {
        // Act
        var result = await repository.GetUploadVolumePerDayAsync(
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetUploadVolumePerDayAsync_NullSizeBytes_FallsBackToSiblingUploadedFileAndOmitsZeroByteDays()
    {
        // Arrange
        var alphaHoster = CreateHosterRegistration("Alpha");
        var betaHoster = CreateHosterRegistration("Beta");
        var gammaHoster = CreateHosterRegistration("Gamma");
        var release = AddRelease("Bearcat.Release.UploadVolumeFallback");
        var alphaConfig = AddUploadConfig(release, alphaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);
        var gammaConfig = AddUploadConfig(release, gammaHoster);

        var archive = AddArchive(alphaConfig.ArchiveConfig!);
        var archiveFile1 = AddArchiveFile(archive, "volume.part1.rar");
        var archiveFile2 = AddArchiveFile(archive, "volume.part2.rar");
        var archiveFile3 = AddArchiveFile(archive, "volume.part3.rar");

        var day1Upload = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 9, 3, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            day1Upload,
            "https://alpha.test/part1",
            sizeBytes: null,
            archiveFile: archiveFile1
        );
        AddUploadedFile(
            day1Upload,
            "https://alpha.test/part2",
            sizeBytes: null,
            archiveFile: archiveFile2
        );
        AddUploadedFile(day1Upload, "https://alpha.test/unlinked", sizeBytes: null);

        var day2Upload = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 9, 4, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            day2Upload,
            "https://beta.test/part1",
            sizeBytes: 2_000_000_000L,
            archiveFile: archiveFile1
        );
        AddUploadedFile(
            day2Upload,
            "https://beta.test/part3",
            sizeBytes: 5_000_000_000L,
            archiveFile: archiveFile3
        );

        var day3Upload = AddUpload(
            gammaConfig,
            uploadedAt: new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            day3Upload,
            "https://gamma.test/part3",
            sizeBytes: 1_500_000_000L,
            archiveFile: archiveFile3
        );

        var day4UnknownOnlyUpload = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 9, 6, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            day4UnknownOnlyUpload,
            "https://alpha.test/day4-part2",
            sizeBytes: null,
            archiveFile: archiveFile2
        );
        AddUploadedFile(day4UnknownOnlyUpload, "https://alpha.test/day4-unlinked", sizeBytes: null);

        await DbContext.SaveChangesAsync();

        // Act
        var allDays = await repository.GetUploadVolumePerDayAsync(
            cancellationToken: CancellationToken.None
        );
        var filteredDay1 = await repository.GetUploadVolumePerDayAsync(
            uploadedFrom: new DateOnly(2026, 9, 3),
            uploadedTo: new DateOnly(2026, 9, 3),
            cancellationToken: CancellationToken.None
        );

        // Assert
        allDays.ShouldBe([
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 3), 2_000_000_000L),
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 4), 7_000_000_000L),
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 5), 1_500_000_000L),
        ]);
        filteredDay1.ShouldBe([
            new UploadVolumeDayReadModel(new DateOnly(2026, 9, 3), 2_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetCurrentOnlineVolumeByHosterAsync_EmptyDatabase_ReturnsEmptyList()
    {
        // Act
        var result = await repository.GetCurrentOnlineVolumeByHosterAsync(CancellationToken.None);

        // Assert
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetCurrentOnlineVolumeByHosterAsync_SumsOnlineFilesPerHosterOrderedByBytesDescThenNameAsc()
    {
        // Arrange
        var zetaHoster = CreateHosterRegistration("Zeta");
        var betaHoster = CreateHosterRegistration("Beta");
        var alphaHoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.CurrentOnlineVolume");
        var zetaOnlineConfig = AddUploadConfig(release, zetaHoster);
        var zetaPartialConfig = AddUploadConfig(release, zetaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);
        var alphaConfig = AddUploadConfig(release, alphaHoster);

        var zetaOnlineUpload = AddUpload(
            zetaOnlineConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            zetaOnlineUpload,
            "https://zeta.test/1",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            zetaOnlineUpload,
            "https://zeta.test/2",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Online
        );

        var zetaPartialUpload = AddUpload(
            zetaPartialConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.PartiallyOnline
        );
        AddUploadedFile(
            zetaPartialUpload,
            "https://zeta.test/partial-online",
            sizeBytes: 120_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            zetaPartialUpload,
            "https://zeta.test/partial-offline",
            sizeBytes: 80_000_000_000L,
            onlineState: OnlineState.Offline
        );

        var betaOnlineUpload = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            betaOnlineUpload,
            "https://beta.test/1",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Online
        );

        var alphaPartialUpload = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 4, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.PartiallyOnline
        );
        AddUploadedFile(
            alphaPartialUpload,
            "https://alpha.test/online",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            alphaPartialUpload,
            "https://alpha.test/offline",
            sizeBytes: 50_000_000_000L,
            onlineState: OnlineState.Offline
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetCurrentOnlineVolumeByHosterAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterOnlineVolumeReadModel(zetaHoster.Id, "Zeta", 620_000_000_000L),
            new HosterOnlineVolumeReadModel(alphaHoster.Id, "Alpha", 200_000_000_000L),
            new HosterOnlineVolumeReadModel(betaHoster.Id, "Beta", 200_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetCurrentOnlineVolumeByHosterAsync_ExcludesOfflineUnknownNullNonCompletedAndZeroByteEntries()
    {
        // Arrange
        var includedHoster = CreateHosterRegistration("Included");
        var zeroOnlyHoster = CreateHosterRegistration("ZeroOnly");
        var offlineOnlyHoster = CreateHosterRegistration("OfflineOnly");
        var noUploadsHoster = CreateHosterRegistration("NoUploads");
        DbContext.HosterRegistrations.Add(noUploadsHoster);

        var release = AddRelease("Bearcat.Release.CurrentOnlineVolumeExclusions");
        var includedConfig = AddUploadConfig(release, includedHoster);
        var includedOfflineConfig = AddUploadConfig(release, includedHoster);
        var includedUnknownConfig = AddUploadConfig(release, includedHoster);
        var zeroOnlyConfig = AddUploadConfig(release, zeroOnlyHoster);
        var offlineOnlyConfig = AddUploadConfig(release, offlineOnlyHoster);

        var completedOnline = AddUpload(
            includedConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedOnline,
            "https://included.test/online",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedOnline,
            "https://included.test/unknown-file",
            sizeBytes: 500_000_000_000L,
            onlineState: OnlineState.Unknown
        );
        AddUploadedFile(
            completedOnline,
            "https://included.test/offline-file",
            sizeBytes: 600_000_000_000L,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            completedOnline,
            "https://included.test/null-size",
            sizeBytes: null,
            onlineState: OnlineState.Online
        );

        var completedOfflineUpload = AddUpload(
            includedOfflineConfig,
            uploadedAt: new DateTime(2026, 11, 1, 11, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            completedOfflineUpload,
            "https://included.test/offline-upload-file",
            sizeBytes: 700_000_000_000L,
            onlineState: OnlineState.Online
        );

        var completedUnknownUpload = AddUpload(
            includedUnknownConfig,
            uploadedAt: new DateTime(2026, 11, 1, 11, 30, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Unknown
        );
        AddUploadedFile(
            completedUnknownUpload,
            "https://included.test/unknown-upload-file",
            sizeBytes: 800_000_000_000L,
            onlineState: OnlineState.Online
        );

        var failedUpload = AddUpload(
            includedConfig,
            uploadedAt: new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Failed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            failedUpload,
            "https://included.test/failed",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Online
        );

        var pendingUpload = AddUpload(
            includedConfig,
            uploadedAt: new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Pending,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            pendingUpload,
            "https://included.test/pending",
            sizeBytes: 400_000_000_000L,
            onlineState: OnlineState.Online
        );

        var canceledUpload = AddUpload(
            includedConfig,
            uploadedAt: new DateTime(2026, 11, 2, 14, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Canceled,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            canceledUpload,
            "https://included.test/canceled",
            sizeBytes: 450_000_000_000L,
            onlineState: OnlineState.Online
        );

        var zeroByteUpload = AddUpload(
            zeroOnlyConfig,
            uploadedAt: new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            zeroByteUpload,
            "https://zero.test/empty",
            sizeBytes: 0L,
            onlineState: OnlineState.Online
        );

        var offlineOnlyUpload = AddUpload(
            offlineOnlyConfig,
            uploadedAt: new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            offlineOnlyUpload,
            "https://offline.test/1",
            sizeBytes: 250_000_000_000L,
            onlineState: OnlineState.Offline
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetCurrentOnlineVolumeByHosterAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterOnlineVolumeReadModel(includedHoster.Id, "Included", 100_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetCurrentOnlineVolumeByHosterAsync_ExcludesSupersededCompletedUploadsAndKeepsLatestCompletedUpload()
    {
        // Arrange
        var reuploadedOnlineHoster = CreateHosterRegistration("ReuploadedOnline");
        var reuploadedPartialHoster = CreateHosterRegistration("ReuploadedPartial");
        var supersededByOfflineHoster = CreateHosterRegistration("SupersededByOffline");
        var followedByFailedHoster = CreateHosterRegistration("FollowedByFailed");

        var release = AddRelease("Bearcat.Release.CurrentOnlineVolumeSuperseded");
        var reuploadedOnlineConfig = AddUploadConfig(release, reuploadedOnlineHoster);
        var reuploadedPartialConfig = AddUploadConfig(release, reuploadedPartialHoster);
        var supersededByOfflineConfig = AddUploadConfig(release, supersededByOfflineHoster);
        var followedByFailedConfig = AddUploadConfig(release, followedByFailedHoster);

        var olderOnlineUpload = AddUpload(
            reuploadedOnlineConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            olderOnlineUpload,
            "https://reuploaded-online.test/old",
            sizeBytes: 400_000_000_000L,
            onlineState: OnlineState.Online
        );

        var olderPartialUpload = AddUpload(
            reuploadedPartialConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.PartiallyOnline
        );
        AddUploadedFile(
            olderPartialUpload,
            "https://reuploaded-partial.test/old-online",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            olderPartialUpload,
            "https://reuploaded-partial.test/old-offline",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Offline
        );

        var olderOnlineBeforeOffline = AddUpload(
            supersededByOfflineConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            olderOnlineBeforeOffline,
            "https://superseded-offline.test/old-online",
            sizeBytes: 500_000_000_000L,
            onlineState: OnlineState.Online
        );

        var completedBeforeFailed = AddUpload(
            followedByFailedConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedBeforeFailed,
            "https://followed-by-failed.test/online",
            sizeBytes: 250_000_000_000L,
            onlineState: OnlineState.Online
        );

        await DbContext.SaveChangesAsync();

        var newerOnlineUpload = AddUpload(
            reuploadedOnlineConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            newerOnlineUpload,
            "https://reuploaded-online.test/new",
            sizeBytes: 150_000_000_000L,
            onlineState: OnlineState.Online
        );

        var newerFromPartialUpload = AddUpload(
            reuploadedPartialConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            newerFromPartialUpload,
            "https://reuploaded-partial.test/new",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Online
        );

        var newerOfflineUpload = AddUpload(
            supersededByOfflineConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            newerOfflineUpload,
            "https://superseded-offline.test/new-offline",
            sizeBytes: 500_000_000_000L,
            onlineState: OnlineState.Offline
        );

        var newerFailedUpload = AddUpload(
            followedByFailedConfig,
            uploadedAt: null,
            uploadState: UploadState.Failed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            newerFailedUpload,
            "https://followed-by-failed.test/failed",
            sizeBytes: 900_000_000_000L,
            onlineState: OnlineState.Online
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetCurrentOnlineVolumeByHosterAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterOnlineVolumeReadModel(
                followedByFailedHoster.Id,
                "FollowedByFailed",
                250_000_000_000L
            ),
            new HosterOnlineVolumeReadModel(
                reuploadedOnlineHoster.Id,
                "ReuploadedOnline",
                150_000_000_000L
            ),
            new HosterOnlineVolumeReadModel(
                reuploadedPartialHoster.Id,
                "ReuploadedPartial",
                100_000_000_000L
            ),
        ]);
    }

    [Test]
    public async Task GetCurrentOnlineVolumeByHosterAsync_NullSizeBytes_FallsBackToSiblingUploadedFileWithSameArchiveFileId()
    {
        // Arrange
        var alphaHoster = CreateHosterRegistration("Alpha");
        var betaHoster = CreateHosterRegistration("Beta");
        var gammaHoster = CreateHosterRegistration("Gamma");
        var release = AddRelease("Bearcat.Release.CurrentOnlineVolumeFallback");
        var alphaConfig = AddUploadConfig(release, alphaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);
        var gammaConfig = AddUploadConfig(release, gammaHoster);

        var archive = AddArchive(alphaConfig.ArchiveConfig!);
        var archiveFile1 = AddArchiveFile(archive, "release.part1.rar");
        var archiveFile2 = AddArchiveFile(archive, "release.part2.rar");
        var archiveFile3 = AddArchiveFile(archive, "release.part3.rar");

        var alphaUpload = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 5, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            alphaUpload,
            "https://alpha.test/part1",
            sizeBytes: null,
            onlineState: OnlineState.Online,
            archiveFile: archiveFile1
        );
        AddUploadedFile(
            alphaUpload,
            "https://alpha.test/part2",
            sizeBytes: null,
            onlineState: OnlineState.Online,
            archiveFile: archiveFile2
        );
        AddUploadedFile(
            alphaUpload,
            "https://alpha.test/unlinked",
            sizeBytes: null,
            onlineState: OnlineState.Online
        );

        var betaOfflineUpload = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 11, 5, 11, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            betaOfflineUpload,
            "https://beta.test/part1",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Offline,
            archiveFile: archiveFile1
        );
        AddUploadedFile(
            betaOfflineUpload,
            "https://beta.test/part2",
            sizeBytes: null,
            onlineState: OnlineState.Offline,
            archiveFile: archiveFile2
        );
        AddUploadedFile(
            betaOfflineUpload,
            "https://beta.test/part3",
            sizeBytes: 500_000_000_000L,
            onlineState: OnlineState.Offline,
            archiveFile: archiveFile3
        );

        var gammaUpload = AddUpload(
            gammaConfig,
            uploadedAt: new DateTime(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            gammaUpload,
            "https://gamma.test/part3",
            sizeBytes: 150_000_000_000L,
            onlineState: OnlineState.Online,
            archiveFile: archiveFile3
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetCurrentOnlineVolumeByHosterAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterOnlineVolumeReadModel(alphaHoster.Id, "Alpha", 300_000_000_000L),
            new HosterOnlineVolumeReadModel(gammaHoster.Id, "Gamma", 150_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetUploadOutcomesPerDayAsync_GroupsOutcomesUsingUploadedAtFallbackAndRespectsFilters()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.Outcomes");
        var uploadConfig = AddUploadConfig(release, hoster);

        AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 9, 3, 14, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            createdAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 9, 3, 20, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Failed,
            createdAt: new DateTime(2026, 9, 3, 8, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Canceled,
            createdAt: new DateTime(2026, 9, 3, 23, 59, 59, DateTimeKind.Utc)
        );

        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Pending,
            createdAt: new DateTime(2026, 9, 3, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Uploading,
            createdAt: new DateTime(2026, 9, 4, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.WaitingForArchive,
            createdAt: new DateTime(2026, 9, 4, 12, 0, 0, DateTimeKind.Utc)
        );

        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Failed,
            createdAt: new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Canceled,
            createdAt: new DateTime(2026, 9, 4, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Canceled,
            createdAt: new DateTime(2026, 9, 4, 15, 0, 0, DateTimeKind.Utc)
        );

        AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 9, 5, 0, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed
        );

        await DbContext.SaveChangesAsync();

        // Act
        var allDays = await repository.GetUploadOutcomesPerDayAsync(
            cancellationToken: CancellationToken.None
        );
        var filteredDays = await repository.GetUploadOutcomesPerDayAsync(
            from: new DateOnly(2026, 9, 4),
            to: new DateOnly(2026, 9, 4),
            cancellationToken: CancellationToken.None
        );

        // Assert
        allDays.ShouldBe([
            new UploadOutcomeDayReadModel(new DateOnly(2026, 9, 3), 2, 1, 1),
            new UploadOutcomeDayReadModel(new DateOnly(2026, 9, 4), 0, 1, 2),
            new UploadOutcomeDayReadModel(new DateOnly(2026, 9, 5), 1, 0, 0),
        ]);
        filteredDays.ShouldBe([new UploadOutcomeDayReadModel(new DateOnly(2026, 9, 4), 0, 1, 2)]);
    }

    [Test]
    public async Task GetHosterHealthAsync_AggregatesOnlineStatesAndFailuresOrderedByTotalCompletedThenName()
    {
        // Arrange
        var zetaHoster = CreateHosterRegistration("Zeta");
        var alphaHoster = CreateHosterRegistration(
            "Alpha",
            isActive: true,
            requiresCaptchaVerification: true
        );
        var betaHoster = CreateHosterRegistration(
            "Beta",
            isActive: false,
            hasUnreadableSecrets: true
        );
        var emptyHoster = CreateHosterRegistration("Gamma");
        DbContext.HosterRegistrations.AddRange(zetaHoster, alphaHoster, betaHoster, emptyHoster);

        var release = AddRelease("Bearcat.Release.HosterHealth");

        var zetaOnlineConfig1 = AddUploadConfig(release, zetaHoster);
        var zetaOnlineConfig2 = AddUploadConfig(release, zetaHoster);
        var zetaPartialConfig = AddUploadConfig(release, zetaHoster);
        var zetaOfflineConfig = AddUploadConfig(release, zetaHoster);
        var zetaPendingOnlyConfig = AddUploadConfig(release, zetaHoster);
        AddUpload(zetaOnlineConfig1, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(zetaOnlineConfig2, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(
            zetaPartialConfig,
            DateTime.UtcNow,
            UploadState.Completed,
            OnlineState.PartiallyOnline
        );
        AddUpload(zetaOfflineConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);
        AddUpload(zetaOfflineConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);
        AddUpload(
            zetaPendingOnlyConfig,
            uploadedAt: null,
            UploadState.Pending,
            OnlineState.Unknown
        );

        var alphaOnlineConfig = AddUploadConfig(release, alphaHoster);
        var alphaUnknownConfig = AddUploadConfig(release, alphaHoster);
        AddUpload(alphaOnlineConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(alphaUnknownConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Unknown);
        AddUpload(alphaUnknownConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);
        AddUpload(alphaUnknownConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);

        var betaOfflineConfig1 = AddUploadConfig(release, betaHoster);
        var betaOfflineConfig2 = AddUploadConfig(release, betaHoster);
        AddUpload(betaOfflineConfig1, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);
        AddUpload(betaOfflineConfig2, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetHosterHealthAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterHealthReadModel(zetaHoster.Id, "Zeta", true, false, false, 2, 1, 1, 0, 1),
            new HosterHealthReadModel(alphaHoster.Id, "Alpha", true, true, false, 1, 0, 0, 1, 2),
            new HosterHealthReadModel(betaHoster.Id, "Beta", false, false, true, 0, 0, 2, 0, 0),
            new HosterHealthReadModel(emptyHoster.Id, "Gamma", true, false, false, 0, 0, 0, 0, 0),
        ]);
    }

    [Test]
    public async Task GetHosterHealthAsync_CountsEffectiveOnlineStatePerUploadConfigIncludingReuploadsAndAccountPools()
    {
        // Arrange
        var directHoster = CreateHosterRegistration("Direct");
        var poolHosterA = CreateHosterRegistration("PoolA");
        var poolHosterB = CreateHosterRegistration("PoolB");
        DbContext.HosterRegistrations.AddRange(directHoster, poolHosterA, poolHosterB);

        var pool = new HosterAccountPool
        {
            Name = "Main Pool",
            HosterClassName = "PoolHoster",
            Members =
            [
                new HosterAccountPoolMember { HosterRegistration = poolHosterA, Priority = 1 },
                new HosterAccountPoolMember { HosterRegistration = poolHosterB, Priority = 2 },
            ],
        };
        DbContext.HosterAccountPools.Add(pool);

        var release = AddRelease("Bearcat.Release.HosterHealthReuploads");

        var reuploadedOnlineConfig = AddUploadConfig(release, directHoster);
        var partialConfig = AddUploadConfig(release, directHoster);
        var doubleOfflineConfig = AddUploadConfig(release, directHoster);
        var supersededOnlineByOfflineConfig = AddUploadConfig(release, directHoster);
        var onlineFollowedByFailedConfig = AddUploadConfig(release, directHoster);
        var poolConfig = AddPoolUploadConfig(release, pool);
        var poolSupersededOnlineConfig = AddPoolUploadConfig(release, pool);

        AddUpload(
            reuploadedOnlineConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            partialConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            doubleOfflineConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            supersededOnlineByOfflineConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Online
        );
        AddUpload(
            onlineFollowedByFailedConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Online
        );
        AddUpload(
            poolConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline,
            hosterRegistration: poolHosterA
        );
        AddUpload(
            poolSupersededOnlineConfig,
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Online,
            hosterRegistration: poolHosterA
        );
        await DbContext.SaveChangesAsync();

        AddUpload(
            reuploadedOnlineConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            partialConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.PartiallyOnline
        );
        AddUpload(
            doubleOfflineConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            supersededOnlineByOfflineConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline
        );
        AddUpload(
            onlineFollowedByFailedConfig,
            uploadedAt: null,
            UploadState.Failed,
            OnlineState.Unknown
        );
        AddUpload(
            poolConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Online,
            hosterRegistration: poolHosterB
        );
        AddUpload(
            poolSupersededOnlineConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Offline,
            hosterRegistration: poolHosterB
        );
        await DbContext.SaveChangesAsync();

        AddUpload(
            reuploadedOnlineConfig,
            new DateTime(2026, 9, 3, 10, 0, 0, DateTimeKind.Utc),
            UploadState.Completed,
            OnlineState.Online
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetHosterHealthAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([
            new HosterHealthReadModel(directHoster.Id, "Direct", true, false, false, 2, 1, 2, 0, 1),
            new HosterHealthReadModel(poolHosterB.Id, "PoolB", true, false, false, 1, 0, 1, 0, 0),
            new HosterHealthReadModel(poolHosterA.Id, "PoolA", true, false, false, 0, 0, 0, 0, 0),
        ]);
    }

    [Test]
    public async Task GetReleaseDistributionAsync_EmptyDatabase_ReturnsZeroCounts()
    {
        // Act
        var result = await repository.GetReleaseDistributionAsync(CancellationToken.None);

        // Assert
        result.TotalCollectionCount.ShouldBe(0);
        result.ByContentType.ShouldBeEmpty();
        result.ByReleaseGroup.ShouldBeEmpty();
    }

    [Test]
    public async Task GetReleaseDistributionAsync_CountsCollectionsContentTypesAndReleaseGroups()
    {
        // Arrange
        var groupAlpha = AddReleaseGroup("AlphaGroup");
        var groupBeta = AddReleaseGroup("BetaGroup");
        var groupGamma = AddReleaseGroup("GammaGroup");

        AddRelease("Movie.1", releaseGroup: groupBeta, contentType: ReleaseContentType.Movie);
        AddRelease("Movie.2", releaseGroup: groupBeta, contentType: ReleaseContentType.Movie);
        AddRelease("Movie.3", releaseGroup: groupBeta, contentType: ReleaseContentType.Movie);
        AddRelease(
            "Episode.1",
            releaseGroup: groupAlpha,
            contentType: ReleaseContentType.TvShowEpisode
        );
        AddRelease(
            "Episode.2",
            releaseGroup: groupGamma,
            contentType: ReleaseContentType.TvShowEpisode
        );
        AddRelease("Game.1", releaseGroup: groupAlpha, contentType: ReleaseContentType.Game);
        AddRelease("Game.2", releaseGroup: groupGamma, contentType: ReleaseContentType.Game);

        DbContext.ReleaseCollections.AddRange(
            new ReleaseCollection
            {
                Key = "show-1",
                Name = "Show 1",
                ReleaseContentType = ReleaseContentType.TvShowEpisode,
                ReleaseGroup = groupAlpha,
                CreatedAt = DateTime.UtcNow,
            },
            new ReleaseCollection
            {
                Key = "show-2",
                Name = "Show 2",
                ReleaseContentType = ReleaseContentType.TvShowEpisode,
                ReleaseGroup = groupBeta,
                CreatedAt = DateTime.UtcNow,
            }
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetReleaseDistributionAsync(CancellationToken.None);

        // Assert
        result.TotalCollectionCount.ShouldBe(2);
        result.ByContentType.ShouldBe([
            new ReleaseContentTypeCountReadModel(ReleaseContentType.Movie, 3),
            new ReleaseContentTypeCountReadModel(ReleaseContentType.TvShowEpisode, 2),
            new ReleaseContentTypeCountReadModel(ReleaseContentType.Game, 2),
        ]);
        result.ByReleaseGroup.ShouldBe([
            new ReleaseGroupCountReadModel(groupBeta.Id, "BetaGroup", 3),
            new ReleaseGroupCountReadModel(groupAlpha.Id, "AlphaGroup", 2),
            new ReleaseGroupCountReadModel(groupGamma.Id, "GammaGroup", 2),
        ]);
    }

    [Test]
    public async Task GetReleasesCreatedPerDayAsync_GroupsByCreatedDateAndRespectsFilters()
    {
        // Arrange
        var group = AddReleaseGroup("Main");
        AddRelease(
            "Release.1",
            releaseGroup: group,
            createdAt: new DateTime(2026, 9, 2, 23, 59, 59, DateTimeKind.Utc)
        );
        AddRelease(
            "Release.2",
            releaseGroup: group,
            createdAt: new DateTime(2026, 9, 3, 0, 0, 0, DateTimeKind.Utc)
        );
        AddRelease(
            "Release.3",
            releaseGroup: group,
            createdAt: new DateTime(2026, 9, 3, 18, 30, 0, DateTimeKind.Utc)
        );
        AddRelease(
            "Release.4",
            releaseGroup: group,
            createdAt: new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var allDays = await repository.GetReleasesCreatedPerDayAsync(
            cancellationToken: CancellationToken.None
        );
        var filteredDays = await repository.GetReleasesCreatedPerDayAsync(
            from: new DateOnly(2026, 9, 3),
            to: new DateOnly(2026, 9, 4),
            cancellationToken: CancellationToken.None
        );

        // Assert
        allDays.ShouldBe([
            new ReleaseCreatedDayReadModel(new DateOnly(2026, 9, 2), 1),
            new ReleaseCreatedDayReadModel(new DateOnly(2026, 9, 3), 2),
            new ReleaseCreatedDayReadModel(new DateOnly(2026, 9, 5), 1),
        ]);
        filteredDays.ShouldBe([new ReleaseCreatedDayReadModel(new DateOnly(2026, 9, 3), 2)]);
    }

    [Test]
    public async Task GetTopReleasesByDownloadsAsync_ExcludesZeroDownloadsOrdersByDownloadsThenCreatedAtAndRespectsLimit()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var group = AddReleaseGroup("Main");

        var zeroDownloadsRelease = AddRelease(
            "Zero.Downloads",
            releaseGroup: group,
            contentType: ReleaseContentType.Movie,
            createdAt: new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc)
        );
        var zeroConfig = AddUploadConfig(zeroDownloadsRelease, hoster);
        var zeroUpload = AddUpload(zeroConfig, DateTime.UtcNow, onlineState: OnlineState.Online);
        AddUploadedFile(zeroUpload, "https://example.test/zero", downloadCount: 0);

        var olderTieRelease = AddRelease(
            "Older.Tie",
            releaseGroup: group,
            contentType: ReleaseContentType.Movie,
            createdAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        var olderTieConfig = AddUploadConfig(olderTieRelease, hoster);
        var olderTieUpload = AddUpload(
            olderTieConfig,
            DateTime.UtcNow,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(olderTieUpload, "https://example.test/older-tie", downloadCount: 50);

        var newerTieRelease = AddRelease(
            "Newer.Tie",
            releaseGroup: group,
            contentType: ReleaseContentType.TvShowEpisode,
            createdAt: new DateTime(2026, 9, 4, 10, 0, 0, DateTimeKind.Utc)
        );
        var newerTieConfig = AddUploadConfig(newerTieRelease, hoster);
        var newerTieUpload = AddUpload(
            newerTieConfig,
            DateTime.UtcNow,
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(newerTieUpload, "https://example.test/newer-tie", downloadCount: 50);

        var topRelease = AddRelease(
            "Top.Release",
            releaseGroup: group,
            contentType: ReleaseContentType.Game,
            createdAt: new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc)
        );
        var topConfig = AddUploadConfig(topRelease, hoster);
        var topUpload1 = AddUpload(topConfig, DateTime.UtcNow, onlineState: OnlineState.Online);
        var topUpload2 = AddUpload(topConfig, DateTime.UtcNow, onlineState: OnlineState.Online);
        AddUploadedFile(topUpload1, "https://example.test/top-1", downloadCount: 100);
        AddUploadedFile(topUpload2, "https://example.test/top-2", downloadCount: 40);

        await DbContext.SaveChangesAsync();

        // Act
        var topTwo = await repository.GetTopReleasesByDownloadsAsync(
            limit: 2,
            cancellationToken: CancellationToken.None
        );
        var allTop = await repository.GetTopReleasesByDownloadsAsync(
            limit: 8,
            cancellationToken: CancellationToken.None
        );

        // Assert
        topTwo.ShouldBe([
            new TopReleaseReadModel(
                topRelease.Id,
                "Top.Release",
                ReleaseContentType.Game,
                OnlineState.Online,
                140,
                topRelease.CreatedAt
            ),
            new TopReleaseReadModel(
                newerTieRelease.Id,
                "Newer.Tie",
                ReleaseContentType.TvShowEpisode,
                OnlineState.Offline,
                50,
                newerTieRelease.CreatedAt
            ),
        ]);
        allTop.Count.ShouldBe(3);
        allTop[2].ReleaseId.ShouldBe(olderTieRelease.Id);
    }

    [Test]
    public async Task GetPostingActivityPerDayAsync_AggregatesKindsCombinesFailuresAndRespectsFilters()
    {
        // Arrange
        DbContext.ForumPostingActivities.AddRange(
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 9, 0, 0, DateTimeKind.Utc),
                "Release.1",
                ForumPostingActivityKind.Posted
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 10, 0, 0, DateTimeKind.Utc),
                "Release.2",
                ForumPostingActivityKind.Posted
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 11, 0, 0, DateTimeKind.Utc),
                "Release.3",
                ForumPostingActivityKind.Updated
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 12, 0, 0, DateTimeKind.Utc),
                "Release.4",
                ForumPostingActivityKind.PostFailed
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 13, 0, 0, DateTimeKind.Utc),
                "Release.5",
                ForumPostingActivityKind.UpdateFailed
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 3, 14, 0, 0, DateTimeKind.Utc),
                "Release.6",
                ForumPostingActivityKind.ThreadSelectionNeeded
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 4, 15, 0, 0, DateTimeKind.Utc),
                "Release.ManualOnly",
                ForumPostingActivityKind.LocationAddedManually
            ),
            CreatePostingActivity(
                new DateTime(2026, 9, 5, 8, 0, 0, DateTimeKind.Utc),
                "Release.7",
                ForumPostingActivityKind.Updated
            )
        );
        await DbContext.SaveChangesAsync();

        // Act
        var allDays = await repository.GetPostingActivityPerDayAsync(
            cancellationToken: CancellationToken.None
        );
        var filteredDays = await repository.GetPostingActivityPerDayAsync(
            from: new DateOnly(2026, 9, 4),
            to: new DateOnly(2026, 9, 5),
            cancellationToken: CancellationToken.None
        );

        // Assert
        allDays.ShouldBe([
            new PostingActivityDayReadModel(new DateOnly(2026, 9, 3), 2, 1, 2, 1),
            new PostingActivityDayReadModel(new DateOnly(2026, 9, 5), 0, 1, 0, 0),
        ]);
        filteredDays.ShouldBe([
            new PostingActivityDayReadModel(new DateOnly(2026, 9, 5), 0, 1, 0, 0),
        ]);
    }

    [Test]
    public async Task GetRecentPostingActivitiesAsync_ReturnsLatestOrderedByOccurredAtDescThenIdDesc()
    {
        // Arrange
        var release = AddRelease("Bearcat.Release.RecentPosting");
        var collection = new ReleaseCollection
        {
            Key = "recent-collection",
            Name = "Recent Collection",
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseGroup = release.ReleaseGroup,
            CreatedAt = DateTime.UtcNow,
        };
        DbContext.ReleaseCollections.Add(collection);
        await DbContext.SaveChangesAsync();

        var older = CreatePostingActivity(
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc),
            "Older.Release",
            ForumPostingActivityKind.Posted,
            releaseId: release.Id,
            siteName: "ForumA",
            url: "https://forum.example/1"
        );
        var sameTimeFirst = CreatePostingActivity(
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            "SameTime.First",
            ForumPostingActivityKind.PostFailed,
            releaseId: release.Id,
            siteName: "ForumA",
            errorMessage: "Timeout"
        );
        var sameTimeSecond = CreatePostingActivity(
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            "SameTime.Second",
            ForumPostingActivityKind.Updated,
            releaseCollectionId: collection.Id,
            siteName: "ForumB",
            url: "https://forum.example/2"
        );

        DbContext.ForumPostingActivities.Add(older);
        await DbContext.SaveChangesAsync();
        DbContext.ForumPostingActivities.Add(sameTimeFirst);
        await DbContext.SaveChangesAsync();
        DbContext.ForumPostingActivities.Add(sameTimeSecond);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetRecentPostingActivitiesAsync(
            limit: 2,
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new RecentPostingActivityReadModel(
                sameTimeSecond.Id,
                sameTimeSecond.OccurredAt,
                null,
                collection.Id,
                "SameTime.Second",
                "ForumB",
                ForumPostingActivityKind.Updated,
                "https://forum.example/2",
                null
            ),
            new RecentPostingActivityReadModel(
                sameTimeFirst.Id,
                sameTimeFirst.OccurredAt,
                release.Id,
                null,
                "SameTime.First",
                "ForumA",
                ForumPostingActivityKind.PostFailed,
                null,
                "Timeout"
            ),
        ]);
    }

    [Test]
    public async Task GetAttentionSummaryAsync_EmptyDatabase_ReturnsAllZeros()
    {
        // Act
        var result = await repository.GetAttentionSummaryAsync(CancellationToken.None);

        // Assert
        result.ShouldBe(
            new DashboardAttentionSummaryReadModel(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0L)
        );
    }

    [Test]
    public async Task GetAttentionSummaryAsync_PopulatedDatabase_ReturnsAccurateCountsAndByteTotals()
    {
        // Arrange
        var activeCaptchaHoster = CreateHosterRegistration(
            "CaptchaActive",
            isActive: true,
            requiresCaptchaVerification: true
        );
        var inactiveCaptchaHoster = CreateHosterRegistration(
            "CaptchaInactive",
            isActive: false,
            requiresCaptchaVerification: true
        );
        var unreadableSecretsHoster = CreateHosterRegistration(
            "UnreadableSecrets",
            isActive: true,
            hasUnreadableSecrets: true
        );
        var healthyHoster = CreateHosterRegistration("Healthy");
        DbContext.HosterRegistrations.AddRange(
            activeCaptchaHoster,
            inactiveCaptchaHoster,
            unreadableSecretsHoster,
            healthyHoster
        );

        var failedQualityRelease = AddRelease(
            "Release.FailedQuality",
            qualityGateState: QualityGateState.Failed
        );
        var passedQualityRelease = AddRelease(
            "Release.PassedQuality",
            qualityGateState: QualityGateState.Passed
        );

        var uploadConfig = AddUploadConfig(failedQualityRelease, healthyHoster);
        AddUpload(uploadConfig, uploadedAt: null, uploadState: UploadState.Failed);
        AddUpload(uploadConfig, uploadedAt: null, uploadState: UploadState.Failed);
        AddUpload(uploadConfig, uploadedAt: DateTime.UtcNow, uploadState: UploadState.Completed);

        DbContext.Archives.AddRange(
            new Archive
            {
                ArchiveConfig = uploadConfig.ArchiveConfig!,
                ArchiveFolderPath = "/tmp/archive-1",
                CreatedAt = DateTime.UtcNow,
                ArchiveState = ArchiveState.CreationFailed,
                ArchiveFileSizeMb = 512,
            },
            new Archive
            {
                ArchiveConfig = uploadConfig.ArchiveConfig!,
                ArchiveFolderPath = "/tmp/archive-2",
                CreatedAt = DateTime.UtcNow,
                ArchiveState = ArchiveState.MissingFiles,
                ArchiveFileSizeMb = 512,
            },
            new Archive
            {
                ArchiveConfig = uploadConfig.ArchiveConfig!,
                ArchiveFolderPath = "/tmp/archive-3",
                CreatedAt = DateTime.UtcNow,
                ArchiveState = ArchiveState.MissingFiles,
                ArchiveFileSizeMb = 512,
            },
            new Archive
            {
                ArchiveConfig = uploadConfig.ArchiveConfig!,
                ArchiveFolderPath = "/tmp/archive-4",
                CreatedAt = DateTime.UtcNow,
                ArchiveState = ArchiveState.Created,
                ArchiveFileSizeMb = 512,
            }
        );

        var crypter = new LinkCrypterRegistration
        {
            Name = "CrypterA",
            LinkCrypterClassName = "CrypterAClass",
            SerializedConfig = "{}",
            IsActive = true,
        };
        DbContext.LinkCrypterContainers.AddRange(
            new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.Release,
                LinkCrypterRegistration = crypter,
                ContainerUrl = "https://crypter.example/1",
                State = LinkCrypterContainerState.Created,
                CreatedAt = DateTime.UtcNow,
            },
            new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.Release,
                LinkCrypterRegistration = crypter,
                ContainerUrl = string.Empty,
                State = LinkCrypterContainerState.CreationFailed,
                CreatedAt = DateTime.UtcNow,
            },
            new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.Release,
                LinkCrypterRegistration = crypter,
                ContainerUrl = "https://crypter.example/3",
                State = LinkCrypterContainerState.UpdateFailed,
                CreatedAt = DateTime.UtcNow,
            }
        );

        var site = new DistributionSiteRegistration
        {
            Name = "SiteA",
            DistributionSiteClassName = "SiteAClass",
            SerializedConfig = "{}",
            IsActive = true,
        };
        DbContext.ForumPostingFailures.AddRange(
            new ForumPostingFailure
            {
                Release = failedQualityRelease,
                DistributionSiteRegistration = site,
                FailedAttemptCount = 3,
                LastErrorMessage = "Post failed",
                State = ForumPostingFailureState.RetryScheduled,
            },
            new ForumPostingFailure
            {
                Release = passedQualityRelease,
                DistributionSiteRegistration = site,
                FailedAttemptCount = 5,
                LastErrorMessage = "Gave up",
                State = ForumPostingFailureState.GaveUp,
            }
        );

        DbContext.BackgroundTaskStates.AddRange(
            new BackgroundTaskState
            {
                Key = "task-1",
                DisplayName = "Task 1",
                IsEnabled = true,
                DefaultInterval = TimeSpan.FromMinutes(5),
                LastExecutionStatus = BackgroundTaskExecutionStatus.Error,
                UpdatedAt = DateTime.UtcNow,
            },
            new BackgroundTaskState
            {
                Key = "task-2",
                DisplayName = "Task 2",
                IsEnabled = true,
                DefaultInterval = TimeSpan.FromMinutes(10),
                LastExecutionStatus = BackgroundTaskExecutionStatus.Success,
                UpdatedAt = DateTime.UtcNow,
            },
            new BackgroundTaskState
            {
                Key = "task-3",
                DisplayName = "Task 3",
                IsEnabled = false,
                DefaultInterval = TimeSpan.FromMinutes(15),
                LastExecutionStatus = BackgroundTaskExecutionStatus.Canceled,
                UpdatedAt = DateTime.UtcNow,
            }
        );

        DbContext.RemoteSourceDownloads.AddRange(
            CreateRemoteSourceDownload("/remote/1", RemoteSourceDownloadState.Failed, 500_000),
            CreateRemoteSourceDownload(
                "/remote/2",
                RemoteSourceDownloadState.Downloaded,
                1_500_000_000L
            ),
            CreateRemoteSourceDownload(
                "/remote/3",
                RemoteSourceDownloadState.ReleaseCreated,
                2_500_000_000L
            ),
            CreateRemoteSourceDownload("/remote/4", RemoteSourceDownloadState.Downloading, 999_999)
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetAttentionSummaryAsync(CancellationToken.None);

        // Assert
        result.ShouldBe(
            new DashboardAttentionSummaryReadModel(
                FailedUploadCount: 2,
                FailedArchiveCount: 1,
                FailedLinkCrypterContainerCount: 2,
                TotalLinkCrypterContainerCount: 3,
                ActiveForumPostingFailureCount: 2,
                FailedQualityGateReleaseCount: 1,
                CaptchaRequiredHosterCount: 1,
                UnreadableSecretsHosterCount: 1,
                FailedBackgroundTaskCount: 1,
                EnabledBackgroundTaskCount: 2,
                TotalBackgroundTaskCount: 3,
                FailedRemoteSourceDownloadCount: 1,
                CompletedRemoteSourceDownloadCount: 2,
                CompletedRemoteSourceDownloadTotalBytes: 4_000_000_000L
            )
        );
    }

    private static HosterRegistration CreateHosterRegistration(
        string name,
        bool isActive = true,
        bool requiresCaptchaVerification = false,
        bool hasUnreadableSecrets = false
    )
    {
        return new HosterRegistration
        {
            Name = name,
            SerializedConfig = "{}",
            HosterClassName = $"{name}Hoster",
            IsActive = isActive,
            RequiresCaptchaVerification = requiresCaptchaVerification,
            HasUnreadableSecrets = hasUnreadableSecrets,
        };
    }

    private ReleaseGroup AddReleaseGroup(string name)
    {
        var group = new ReleaseGroup
        {
            Name = name,
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        DbContext.ReleaseGroups.Add(group);

        return group;
    }

    private Release AddRelease(
        string name,
        ReleaseGroup? releaseGroup = null,
        ReleaseContentType contentType = ReleaseContentType.Movie,
        DateTime? createdAt = null,
        QualityGateState qualityGateState = QualityGateState.NotEvaluated
    )
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = createdAt ?? DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = contentType,
            ReleaseFolderPath = $"/tmp/{name}",
            QualityGateState = qualityGateState,
            ReleaseGroup = releaseGroup
                ?? new ReleaseGroup
                {
                    Name = $"{name} group",
                    EnableAutomaticReuploads = false,
                    NumberOfHoursUntilReupload = 24,
                },
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private UploadConfig AddUploadConfig(Release release, HosterRegistration hosterRegistration)
    {
        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            ArchiveConfig = new ArchiveConfig
            {
                Release = release,
                Name = "Main archive",
                ArchiveFilesBasePath = "/tmp/archive",
                ArchiverName = "zip",
                ArchiveFileSizeMb = 512,
            },
            HosterRegistration = hosterRegistration,
            Name = $"{hosterRegistration.Name} upload",
        };

        DbContext.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    private UploadConfig AddPoolUploadConfig(Release release, HosterAccountPool hosterAccountPool)
    {
        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            ArchiveConfig = new ArchiveConfig
            {
                Release = release,
                Name = "Main archive",
                ArchiveFilesBasePath = "/tmp/archive",
                ArchiverName = "zip",
                ArchiveFileSizeMb = 512,
            },
            HosterAccountPool = hosterAccountPool,
            Name = $"{hosterAccountPool.Name} upload",
        };

        DbContext.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    private Upload AddUpload(
        UploadConfig uploadConfig,
        DateTime? uploadedAt,
        UploadState uploadState = UploadState.Completed,
        OnlineState onlineState = OnlineState.Unknown,
        DateTime? createdAt = null,
        DateTime? notFullyOnlineSince = null,
        DateTime? fullyOfflineSince = null,
        HosterRegistration? hosterRegistration = null
    )
    {
        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = hosterRegistration ?? uploadConfig.HosterRegistration,
            CreatedAt = createdAt ?? uploadedAt ?? DateTime.UtcNow,
            UploadedAt = uploadedAt,
            UploadState = uploadState,
            OnlineState = onlineState,
            NotFullyOnlineSince = notFullyOnlineSince,
            FullyOfflineSince = fullyOfflineSince,
        };

        DbContext.Uploads.Add(upload);

        return upload;
    }

    private Archive AddArchive(ArchiveConfig archiveConfig)
    {
        var archive = new Archive
        {
            ArchiveConfig = archiveConfig,
            ArchiveFolderPath = "/tmp/archive/packed",
            CreatedAt = DateTime.UtcNow,
            ArchiveState = ArchiveState.Created,
            ArchiveFileSizeMb = 512,
        };

        DbContext.Archives.Add(archive);

        return archive;
    }

    private ArchiveFile AddArchiveFile(Archive archive, string fullFileName)
    {
        var archiveFile = new ArchiveFile { Archive = archive, FullFileName = fullFileName };

        DbContext.ArchiveFiles.Add(archiveFile);

        return archiveFile;
    }

    private void AddUploadedFile(
        Upload upload,
        string hosterFileLink,
        long? sizeBytes = null,
        int? downloadCount = null,
        OnlineState? onlineState = null,
        DateTime? checkedAt = null,
        ArchiveFile? archiveFile = null
    )
    {
        DbContext.UploadedFiles.Add(
            new UploadedFile
            {
                Upload = upload,
                ArchiveFile = archiveFile,
                VideoFileRelativePath = archiveFile is null ? "video.mkv" : null,
                HosterFileLink = hosterFileLink,
                SizeBytes = sizeBytes,
                DownloadCount = downloadCount,
                OnlineState = onlineState ?? upload.OnlineState,
                CheckedAt = checkedAt,
                CreatedAt = upload.CreatedAt,
            }
        );
    }

    private static ForumPostingActivity CreatePostingActivity(
        DateTime occurredAt,
        string entityName,
        ForumPostingActivityKind kind,
        int? releaseId = null,
        int? releaseCollectionId = null,
        string? siteName = null,
        string? url = null,
        string? errorMessage = null
    )
    {
        return new ForumPostingActivity
        {
            OccurredAt = occurredAt,
            ReleaseId = releaseId,
            ReleaseCollectionId = releaseCollectionId,
            EntityName = entityName,
            DistributionSiteRegistrationName = siteName,
            Kind = kind,
            Trigger = ForumPostingActivityTrigger.BackgroundTask,
            Url = url,
            ErrorMessage = errorMessage,
        };
    }

    private static RemoteSourceDownload CreateRemoteSourceDownload(
        string remoteFolderPath,
        RemoteSourceDownloadState state,
        long totalBytes
    )
    {
        return new RemoteSourceDownload
        {
            SourceName = "Seedbox",
            RemoteFolderPath = remoteFolderPath,
            FolderName = Path.GetFileName(remoteFolderPath),
            LocalFolderPath = $"/tmp{remoteFolderPath}",
            State = state,
            FileCount = 1,
            TotalBytes = totalBytes,
            LastChangedAt = DateTime.UtcNow,
            DiscoveredAt = DateTime.UtcNow,
        };
    }
}
