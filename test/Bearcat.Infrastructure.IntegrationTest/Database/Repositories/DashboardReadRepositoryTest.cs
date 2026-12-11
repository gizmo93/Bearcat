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
    public async Task GetOnlineVolumeOverTimeAsync_EmptyDatabase_ReturnsEmptyList()
    {
        // Act
        var unbounded = await repository.GetOnlineVolumeOverTimeAsync(
            cancellationToken: CancellationToken.None
        );
        var windowed = await repository.GetOnlineVolumeOverTimeAsync(
            from: new DateOnly(2026, 11, 1),
            to: new DateOnly(2026, 11, 10),
            asOfDate: new DateOnly(2026, 11, 10),
            cancellationToken: CancellationToken.None
        );

        // Assert
        unbounded.ShouldBeEmpty();
        windowed.ShouldBeEmpty();
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeAsync_OnlineFullyOfflineAndPartiallyOnlineUploads_ProducesCumulativeDailySeries()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.OnlineVolume");
        var uploadConfig = AddUploadConfig(release, hoster);

        // Nov 1: Online upload (500 GB across 2 files)
        var onlineUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(onlineUpload, "https://example.test/online-1", sizeBytes: 300_000_000_000L);
        AddUploadedFile(onlineUpload, "https://example.test/online-2", sizeBytes: 200_000_000_000L);

        // Nov 5: Upload (300 GB) that went fully offline on Nov 7 (FullyOfflineSince takes precedence over NotFullyOnlineSince and CheckedAt)
        var offlineUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 5, 14, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline,
            notFullyOnlineSince: new DateTime(2026, 11, 6, 8, 0, 0, DateTimeKind.Utc),
            fullyOfflineSince: new DateTime(2026, 11, 7, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            offlineUpload,
            "https://example.test/offline-1",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Offline,
            checkedAt: new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc)
        );

        // Nov 6: Partially online upload (200 GB total: 120 GB Online, 80 GB Offline, NotFullyOnlineSince = Nov 8)
        var partialUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 6, 18, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.PartiallyOnline,
            notFullyOnlineSince: new DateTime(2026, 11, 8, 9, 30, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            partialUpload,
            "https://example.test/partial-online",
            sizeBytes: 120_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            partialUpload,
            "https://example.test/partial-offline",
            sizeBytes: 80_000_000_000L,
            onlineState: OnlineState.Offline,
            checkedAt: new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc)
        );

        await DbContext.SaveChangesAsync();

        // Act
        var withoutAsOf = await repository.GetOnlineVolumeOverTimeAsync(
            cancellationToken: CancellationToken.None
        );
        var withAsOf = await repository.GetOnlineVolumeOverTimeAsync(
            asOfDate: new DateOnly(2026, 11, 10),
            cancellationToken: CancellationToken.None
        );

        // Assert
        withoutAsOf.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 1), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 2), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 3), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 4), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 5), 800_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 6), 1_000_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 7), 700_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 8), 620_000_000_000L),
        ]);
        withAsOf.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 1), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 2), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 3), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 4), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 5), 800_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 6), 1_000_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 7), 700_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 8), 620_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 9), 620_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 10), 620_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeAsync_WindowedQuery_PreservesBaselineAndClampsToAsOfDate()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.OnlineVolumeWindow");
        var uploadConfig = AddUploadConfig(release, hoster);

        // Prior to window: +500 GB (stays online), +200 GB (goes offline Nov 3) -> baseline before Nov 5 is 500 GB
        var priorOnline = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(priorOnline, "https://example.test/prior-1", sizeBytes: 500_000_000_000L);

        var priorOffline = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline,
            fullyOfflineSince: new DateTime(2026, 11, 3, 15, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(priorOffline, "https://example.test/prior-2", sizeBytes: 200_000_000_000L);

        // Inside window: +300 GB on Nov 5, offline on Nov 7
        var windowUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline,
            fullyOfflineSince: new DateTime(2026, 11, 7, 16, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(windowUpload, "https://example.test/window-1", sizeBytes: 300_000_000_000L);

        await DbContext.SaveChangesAsync();

        // Act
        var inWindow = await repository.GetOnlineVolumeOverTimeAsync(
            from: new DateOnly(2026, 11, 5),
            to: new DateOnly(2026, 11, 7),
            asOfDate: new DateOnly(2026, 11, 10),
            cancellationToken: CancellationToken.None
        );
        var clampedToAsOf = await repository.GetOnlineVolumeOverTimeAsync(
            from: new DateOnly(2026, 11, 6),
            to: new DateOnly(2026, 11, 20),
            asOfDate: new DateOnly(2026, 11, 9),
            cancellationToken: CancellationToken.None
        );
        var futureWindow = await repository.GetOnlineVolumeOverTimeAsync(
            from: new DateOnly(2026, 11, 12),
            to: new DateOnly(2026, 11, 20),
            asOfDate: new DateOnly(2026, 11, 9),
            cancellationToken: CancellationToken.None
        );

        // Assert
        inWindow.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 5), 800_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 6), 800_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 7), 500_000_000_000L),
        ]);
        clampedToAsOf.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 6), 800_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 7), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 8), 500_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 9), 500_000_000_000L),
        ]);
        futureWindow.ShouldBeEmpty();
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeAsync_OfflineWithoutTimestampsOrEarlierThanUpload_NetsOutOnUploadDayAndFallsBackToCheckedAt()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.OnlineVolumeFallbacks");
        var uploadConfig = AddUploadConfig(release, hoster);

        // Nov 1: Baseline 100 GB Online
        var baselineUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(baselineUpload, "https://example.test/base", sizeBytes: 100_000_000_000L);

        // Nov 3: Offline upload with no offline timestamps and no CheckedAt -> nets out on Nov 3
        var noTimestampOffline = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            noTimestampOffline,
            "https://example.test/no-ts",
            sizeBytes: 400_000_000_000L,
            onlineState: OnlineState.Offline,
            checkedAt: null
        );

        // Nov 4: Offline upload whose FullyOfflineSince precedes UploadedAt -> clamped to Nov 4
        var earlierOffline = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 4, 12, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline,
            fullyOfflineSince: new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            earlierOffline,
            "https://example.test/earlier",
            sizeBytes: 250_000_000_000L,
            onlineState: OnlineState.Offline
        );

        // Nov 5: Offline upload with no upload offline timestamps, falling back to file CheckedAt on Nov 6
        var checkedAtFallback = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 5, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline
        );
        AddUploadedFile(
            checkedAtFallback,
            "https://example.test/checked-at",
            sizeBytes: 150_000_000_000L,
            onlineState: OnlineState.Offline,
            checkedAt: new DateTime(2026, 11, 6, 11, 0, 0, DateTimeKind.Utc)
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetOnlineVolumeOverTimeAsync(
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 1), 100_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 2), 100_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 3), 100_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 4), 100_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 5), 250_000_000_000L),
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 6), 100_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeAsync_ExcludesUnknownFilesNullSizesAndNonCompletedUploads()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.OnlineVolumeExclusions");
        var uploadConfig = AddUploadConfig(release, hoster);

        var completedUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedUpload,
            "https://example.test/included",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedUpload,
            "https://example.test/unknown-file",
            sizeBytes: 500_000_000_000L,
            onlineState: OnlineState.Unknown
        );
        AddUploadedFile(
            completedUpload,
            "https://example.test/null-size",
            sizeBytes: null,
            onlineState: OnlineState.Online
        );

        var completedWithoutUploadedAt = AddUpload(
            uploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedWithoutUploadedAt,
            "https://example.test/no-uploaded-at",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Online
        );

        var failedUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Failed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            failedUpload,
            "https://example.test/failed",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Online
        );

        var pendingUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Pending,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            pendingUpload,
            "https://example.test/pending",
            sizeBytes: 400_000_000_000L,
            onlineState: OnlineState.Online
        );

        var canceledUpload = AddUpload(
            uploadConfig,
            uploadedAt: new DateTime(2026, 11, 2, 14, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Canceled,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            canceledUpload,
            "https://example.test/canceled",
            sizeBytes: 450_000_000_000L,
            onlineState: OnlineState.Online
        );

        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetOnlineVolumeOverTimeAsync(
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new OnlineVolumeDayReadModel(new DateOnly(2026, 11, 1), 100_000_000_000L),
        ]);
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeByHosterAsync_EmptyDatabase_ReturnsEmptyList()
    {
        // Act
        var unbounded = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            cancellationToken: CancellationToken.None
        );
        var windowed = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            from: new DateOnly(2026, 11, 1),
            to: new DateOnly(2026, 11, 10),
            asOfDate: new DateOnly(2026, 11, 10),
            cancellationToken: CancellationToken.None
        );

        // Assert
        unbounded.ShouldBeEmpty();
        windowed.ShouldBeEmpty();
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeByHosterAsync_MultipleHostersWithRemovalsAndBaseline_ProducesIndependentAlignedCurvesMatchingTotal()
    {
        // Arrange
        var betaHoster = CreateHosterRegistration("Beta");
        var alphaHoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.OnlineVolumeByHoster");
        var alphaConfig = AddUploadConfig(release, alphaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);

        // Alpha: +500 GB on Nov 1 (stays online), +200 GB on Nov 2 (offline Nov 3) -> baseline before Nov 4 is 500 GB
        var alphaPriorOnline = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(alphaPriorOnline, "https://alpha.test/1", sizeBytes: 500_000_000_000L);

        var alphaPriorOffline = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Offline,
            fullyOfflineSince: new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            alphaPriorOffline,
            "https://alpha.test/2",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Offline
        );

        // Alpha: +150 GB on Nov 5 (stays online)
        var alphaWindowUpload = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 5, 11, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.Online
        );
        AddUploadedFile(alphaWindowUpload, "https://alpha.test/3", sizeBytes: 150_000_000_000L);

        // Beta: starts later on Nov 4 with +300 GB (100 GB goes offline Nov 6 via PartiallyOnline)
        var betaPartialUpload = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc),
            onlineState: OnlineState.PartiallyOnline,
            notFullyOnlineSince: new DateTime(2026, 11, 6, 15, 0, 0, DateTimeKind.Utc)
        );
        AddUploadedFile(
            betaPartialUpload,
            "https://beta.test/online",
            sizeBytes: 200_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            betaPartialUpload,
            "https://beta.test/offline",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Offline
        );

        await DbContext.SaveChangesAsync();

        // Act
        var fullByHoster = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            cancellationToken: CancellationToken.None
        );
        var fullTotal = await repository.GetOnlineVolumeOverTimeAsync(
            cancellationToken: CancellationToken.None
        );
        var windowedByHoster = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            from: new DateOnly(2026, 11, 4),
            to: new DateOnly(2026, 11, 6),
            asOfDate: new DateOnly(2026, 11, 10),
            cancellationToken: CancellationToken.None
        );

        // Assert
        fullByHoster.ShouldBe([
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 1),
                "Alpha",
                500_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(new DateOnly(2026, 11, 1), "Beta", 0L),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 2),
                "Alpha",
                700_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(new DateOnly(2026, 11, 2), "Beta", 0L),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 3),
                "Alpha",
                500_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(new DateOnly(2026, 11, 3), "Beta", 0L),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 4),
                "Alpha",
                500_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 4),
                "Beta",
                300_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 5),
                "Alpha",
                650_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 5),
                "Beta",
                300_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 6),
                "Alpha",
                650_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 6),
                "Beta",
                200_000_000_000L
            ),
        ]);

        fullByHoster
            .GroupBy(entry => entry.Day)
            .Select(group => new OnlineVolumeDayReadModel(
                group.Key,
                group.Sum(entry => entry.OnlineBytes)
            ))
            .ToList()
            .ShouldBe(fullTotal);

        windowedByHoster.ShouldBe([
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 4),
                "Alpha",
                500_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 4),
                "Beta",
                300_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 5),
                "Alpha",
                650_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 5),
                "Beta",
                300_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 6),
                "Alpha",
                650_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 6),
                "Beta",
                200_000_000_000L
            ),
        ]);
    }

    [Test]
    public async Task GetOnlineVolumeOverTimeByHosterAsync_ClampsToAsOfDateAndExcludesUnknownAndNonCompletedUploads()
    {
        // Arrange
        var alphaHoster = CreateHosterRegistration("Alpha");
        var betaHoster = CreateHosterRegistration("Beta");
        var release = AddRelease("Bearcat.Release.OnlineVolumeByHosterExclusions");
        var alphaConfig = AddUploadConfig(release, alphaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);

        var completedAlpha = AddUpload(
            alphaConfig,
            uploadedAt: new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Completed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedAlpha,
            "https://alpha.test/included",
            sizeBytes: 100_000_000_000L,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            completedAlpha,
            "https://alpha.test/unknown",
            sizeBytes: 400_000_000_000L,
            onlineState: OnlineState.Unknown
        );
        AddUploadedFile(
            completedAlpha,
            "https://alpha.test/null-size",
            sizeBytes: null,
            onlineState: OnlineState.Online
        );

        var failedBeta = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Failed,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            failedBeta,
            "https://beta.test/failed",
            sizeBytes: 250_000_000_000L,
            onlineState: OnlineState.Online
        );

        var pendingBeta = AddUpload(
            betaConfig,
            uploadedAt: new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Pending,
            onlineState: OnlineState.Online
        );
        AddUploadedFile(
            pendingBeta,
            "https://beta.test/pending",
            sizeBytes: 300_000_000_000L,
            onlineState: OnlineState.Online
        );

        await DbContext.SaveChangesAsync();

        // Act
        var clamped = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            from: new DateOnly(2026, 11, 1),
            to: new DateOnly(2026, 11, 10),
            asOfDate: new DateOnly(2026, 11, 3),
            cancellationToken: CancellationToken.None
        );
        var futureWindow = await repository.GetOnlineVolumeOverTimeByHosterAsync(
            from: new DateOnly(2026, 11, 5),
            to: new DateOnly(2026, 11, 10),
            asOfDate: new DateOnly(2026, 11, 3),
            cancellationToken: CancellationToken.None
        );

        // Assert
        clamped.ShouldBe([
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 1),
                "Alpha",
                100_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 2),
                "Alpha",
                100_000_000_000L
            ),
            new OnlineVolumeByHosterDayReadModel(
                new DateOnly(2026, 11, 3),
                "Alpha",
                100_000_000_000L
            ),
        ]);
        futureWindow.ShouldBeEmpty();
    }

    [Test]
    public async Task GetUploadOutcomesPerDayAsync_GroupsOutcomesUsingUploadedAtFallbackAndRespectsFilters()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha");
        var release = AddRelease("Bearcat.Release.Outcomes");
        var uploadConfig = AddUploadConfig(release, hoster);

        // Day 1: 2 Completed (UploadedAt), 1 Failed (UploadedAt null -> CreatedAt), 1 Canceled (UploadedAt null -> CreatedAt)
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

        // Non-terminal states should be ignored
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

        // Day 2: 1 Failed, 2 Canceled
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

        // Day 3: 1 Completed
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
        var zetaConfig = AddUploadConfig(release, zetaHoster);
        var alphaConfig = AddUploadConfig(release, alphaHoster);
        var betaConfig = AddUploadConfig(release, betaHoster);

        // Zeta: 4 completed (2 Online, 1 PartiallyOnline, 1 Offline), 1 Failed, 1 Pending (ignored)
        AddUpload(zetaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(zetaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(zetaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.PartiallyOnline);
        AddUpload(zetaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);
        AddUpload(zetaConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);
        AddUpload(zetaConfig, uploadedAt: null, UploadState.Pending, OnlineState.Unknown);

        // Alpha: 2 completed (1 Online, 1 Unknown), 2 Failed
        AddUpload(alphaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Online);
        AddUpload(alphaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Unknown);
        AddUpload(alphaConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);
        AddUpload(alphaConfig, uploadedAt: null, UploadState.Failed, OnlineState.Unknown);

        // Beta: 2 completed (2 Offline), 0 Failed (tie with Alpha -> Alpha before Beta)
        AddUpload(betaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);
        AddUpload(betaConfig, DateTime.UtcNow, UploadState.Completed, OnlineState.Offline);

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

        // Archives: 1 CreationFailed, 1 MissingFiles, 1 Created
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
                ArchiveState = ArchiveState.Created,
                ArchiveFileSizeMb = 512,
            }
        );

        // LinkCrypterContainers: 1 Created, 1 CreationFailed, 1 UpdateFailed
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

        // ForumPostingFailures: 2 active failures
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

        // BackgroundTaskStates: 3 total, 2 enabled, 1 failed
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

        // RemoteSourceDownloads: 1 Failed, 1 Downloaded (1_500_000_000 bytes), 1 ReleaseCreated (2_500_000_000 bytes), 1 Downloading (ignored)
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
                FailedArchiveCount: 2,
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

    private Upload AddUpload(
        UploadConfig uploadConfig,
        DateTime? uploadedAt,
        UploadState uploadState = UploadState.Completed,
        OnlineState onlineState = OnlineState.Unknown,
        DateTime? createdAt = null,
        DateTime? notFullyOnlineSince = null,
        DateTime? fullyOfflineSince = null
    )
    {
        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = uploadConfig.HosterRegistration,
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

    private void AddUploadedFile(
        Upload upload,
        string hosterFileLink,
        long? sizeBytes = null,
        int? downloadCount = null,
        OnlineState? onlineState = null,
        DateTime? checkedAt = null
    )
    {
        DbContext.UploadedFiles.Add(
            new UploadedFile
            {
                Upload = upload,
                VideoFileRelativePath = "video.mkv",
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
