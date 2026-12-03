using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class ReleasePostQueueRequeueRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime UploadedAt = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PostedAt = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);

    private ReleasePostQueueRequeueRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private HosterRegistration activeRegistration = null!;
    private HosterRegistration inactiveRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleasePostQueueRequeueRepository(ReadDbContext, DbContext);

        releaseGroup = new ReleaseGroup
        {
            Name = "Requeue group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        activeRegistration = CreateHosterRegistration("Active", isActive: true);
        inactiveRegistration = CreateHosterRegistration("Inactive", isActive: false);

        DbContext.AddRange(releaseGroup, activeRegistration, inactiveRegistration);
        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetCandidatesAsync_ReleasesInEveryState_ReturnsPostedStateAndCompletedUploadPerRelease()
    {
        // Arrange
        var releases = await AddReleasesInEveryStateAsync();

        // Act
        var result = await repository.GetCandidatesAsync(
            releases.All.Select(release => release.Id).ToList(),
            CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            [
                CreateCandidate(releases.Requeueable, isPosted: true, hasCompletedUpload: true),
                CreateCandidate(releases.NeverPosted, isPosted: false, hasCompletedUpload: true),
                CreateCandidate(
                    releases.WithFailedUpload,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releases.WithInactiveRegistrationUpload,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releases.WithCollectionSlotUpload,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releases.WithoutUploadConfig,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task ClearUploadsPostedAtAsync_SelectedReleases_ClearsUploadsPostedAtOfSelectedReleasesOnly()
    {
        // Arrange
        var releases = await AddReleasesInEveryStateAsync();

        // Act
        await repository.ClearUploadsPostedAtAsync(
            [releases.Requeueable.Id, releases.WithFailedUpload.Id],
            CancellationToken.None
        );

        // Assert
        var uploadsPostedAtByReleaseId = await ReadDbContext.Releases.ToDictionaryAsync(
            release => release.Id,
            release => release.UploadsPostedAt
        );

        uploadsPostedAtByReleaseId[releases.Requeueable.Id].ShouldBeNull();
        uploadsPostedAtByReleaseId[releases.WithFailedUpload.Id].ShouldBeNull();
        uploadsPostedAtByReleaseId[releases.WithInactiveRegistrationUpload.Id].ShouldBe(PostedAt);
        uploadsPostedAtByReleaseId[releases.WithCollectionSlotUpload.Id].ShouldBe(PostedAt);
        uploadsPostedAtByReleaseId[releases.WithoutUploadConfig.Id].ShouldBe(PostedAt);
    }

    private async Task<ReleasesInEveryState> AddReleasesInEveryStateAsync()
    {
        var requeueable = await AddPostedReleaseWithUploadAsync(
            name: "Requeueable",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed
        );

        var neverPosted = await AddPostedReleaseWithUploadAsync(
            name: "NeverPosted",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed
        );

        neverPosted.UploadsPostedAt = null;
        await DbContext.SaveChangesAsync();

        var withFailedUpload = await AddPostedReleaseWithUploadAsync(
            name: "FailedUpload",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Failed
        );

        var withInactiveRegistrationUpload = await AddPostedReleaseWithUploadAsync(
            name: "InactiveRegistration",
            hosterRegistration: inactiveRegistration,
            uploadState: UploadState.Completed
        );

        var withCollectionSlotUpload = await AddPostedReleaseWithUploadAsync(
            name: "CollectionSlot",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed
        );

        withCollectionSlotUpload.UploadConfigs.Single().CollectionUploadSlot =
            new CollectionUploadSlot
            {
                ReleaseCollection = new ReleaseCollection
                {
                    ReleaseGroupId = releaseGroup.Id,
                    Key = "collection",
                    Name = "Collection",
                    CreatedAt = UploadedAt,
                },
                Key = "slot",
                Name = "Slot",
            };

        await DbContext.SaveChangesAsync();

        var withoutUploadConfig = AddRelease("WithoutUploadConfig");
        await DbContext.SaveChangesAsync();

        return new ReleasesInEveryState(
            Requeueable: requeueable,
            NeverPosted: neverPosted,
            WithFailedUpload: withFailedUpload,
            WithInactiveRegistrationUpload: withInactiveRegistrationUpload,
            WithCollectionSlotUpload: withCollectionSlotUpload,
            WithoutUploadConfig: withoutUploadConfig
        );
    }

    private async Task<Release> AddPostedReleaseWithUploadAsync(
        string name,
        HosterRegistration hosterRegistration,
        UploadState uploadState
    )
    {
        var release = AddRelease(name);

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

        DbContext.Uploads.Add(
            new Upload
            {
                UploadConfig = uploadConfig,
                HosterRegistration = hosterRegistration,
                CreatedAt = UploadedAt,
                UploadedAt = uploadState == UploadState.Completed ? UploadedAt : null,
                UploadState = uploadState,
                OnlineState = OnlineState.Online,
            }
        );

        await DbContext.SaveChangesAsync();

        return release;
    }

    private Release AddRelease(string name)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = UploadedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.Movie,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
            UploadsPostedAt = PostedAt,
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private static ReleasePostQueueRequeueCandidate CreateCandidate(
        Release release,
        bool isPosted,
        bool hasCompletedUpload
    )
    {
        return new ReleasePostQueueRequeueCandidate(
            ReleaseId: release.Id,
            IsPosted: isPosted,
            HasCompletedUpload: hasCompletedUpload
        );
    }

    private static HosterRegistration CreateHosterRegistration(string name, bool isActive)
    {
        return new HosterRegistration
        {
            Name = name,
            SerializedConfig = "{}",
            HosterClassName = $"{name}Hoster",
            IsActive = isActive,
        };
    }

    private sealed record ReleasesInEveryState(
        Release Requeueable,
        Release NeverPosted,
        Release WithFailedUpload,
        Release WithInactiveRegistrationUpload,
        Release WithCollectionSlotUpload,
        Release WithoutUploadConfig
    )
    {
        public IReadOnlyList<Release> All =>
            [
                Requeueable,
                NeverPosted,
                WithFailedUpload,
                WithInactiveRegistrationUpload,
                WithCollectionSlotUpload,
                WithoutUploadConfig,
            ];
    }
}
