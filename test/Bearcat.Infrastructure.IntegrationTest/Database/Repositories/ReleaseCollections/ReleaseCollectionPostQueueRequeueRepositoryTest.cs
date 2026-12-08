using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseCollections;

public class ReleaseCollectionPostQueueRequeueRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime UploadedAt = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PostedAt = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RequeuedAt = new(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    private ReleaseCollectionPostQueueRequeueRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private HosterRegistration activeRegistration = null!;
    private HosterRegistration inactiveRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleaseCollectionPostQueueRequeueRepository(ReadDbContext, DbContext);

        releaseGroup = new ReleaseGroup
        {
            Name = "Collection requeue group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        activeRegistration = CreateHosterRegistration("Active", isActive: true);
        inactiveRegistration = CreateHosterRegistration("Inactive", isActive: false);

        DbContext.AddRange(releaseGroup, activeRegistration, inactiveRegistration);
        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetCandidatesAsync_ReleaseCollectionsInEveryState_ReturnsPostedStateAndCompletedSlotUploadPerReleaseCollection()
    {
        // Arrange
        var releaseCollections = await AddReleaseCollectionsInEveryStateAsync();

        // Act
        var result = await repository.GetCandidatesAsync(
            releaseCollections.All.Select(releaseCollection => releaseCollection.Id).ToList(),
            CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            [
                CreateCandidate(
                    releaseCollections.Requeueable,
                    isPosted: true,
                    hasCompletedUpload: true
                ),
                CreateCandidate(
                    releaseCollections.NeverPosted,
                    isPosted: false,
                    hasCompletedUpload: true
                ),
                CreateCandidate(
                    releaseCollections.WithFailedUpload,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releaseCollections.WithInactiveRegistrationUpload,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releaseCollections.WithReleaseUploadOnly,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
                CreateCandidate(
                    releaseCollections.WithoutReleases,
                    isPosted: true,
                    hasCompletedUpload: false
                ),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task MarkRequeuedAsync_SelectedReleaseCollections_ClearsUploadsPostedAtAndSetsPostQueueRequeuedAtOfSelectedReleaseCollectionsOnly()
    {
        // Arrange
        var releaseCollections = await AddReleaseCollectionsInEveryStateAsync();

        // Act
        await repository.MarkRequeuedAsync(
            releaseCollectionIds:
            [
                releaseCollections.Requeueable.Id,
                releaseCollections.WithFailedUpload.Id,
            ],
            requeuedAt: RequeuedAt,
            cancellationToken: CancellationToken.None
        );

        // Assert
        var releaseCollectionsById = await ReadDbContext.ReleaseCollections.ToDictionaryAsync(
            releaseCollection => releaseCollection.Id
        );

        foreach (
            var selectedReleaseCollection in new[]
            {
                releaseCollections.Requeueable,
                releaseCollections.WithFailedUpload,
            }
        )
        {
            var storedReleaseCollection = releaseCollectionsById[selectedReleaseCollection.Id];
            storedReleaseCollection.UploadsPostedAt.ShouldBeNull();
            storedReleaseCollection.PostQueueRequeuedAt.ShouldBe(RequeuedAt);
        }

        foreach (
            var unselectedReleaseCollection in new[]
            {
                releaseCollections.WithInactiveRegistrationUpload,
                releaseCollections.WithReleaseUploadOnly,
                releaseCollections.WithoutReleases,
            }
        )
        {
            var storedReleaseCollection = releaseCollectionsById[unselectedReleaseCollection.Id];
            storedReleaseCollection.UploadsPostedAt.ShouldBe(PostedAt);
            storedReleaseCollection.PostQueueRequeuedAt.ShouldBeNull();
        }
    }

    private async Task<ReleaseCollectionsInEveryState> AddReleaseCollectionsInEveryStateAsync()
    {
        var requeueable = await AddPostedReleaseCollectionWithUploadAsync(
            name: "Requeueable",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed,
            isSlotUpload: true
        );

        var neverPosted = await AddPostedReleaseCollectionWithUploadAsync(
            name: "NeverPosted",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed,
            isSlotUpload: true
        );

        neverPosted.UploadsPostedAt = null;
        await DbContext.SaveChangesAsync();

        var withFailedUpload = await AddPostedReleaseCollectionWithUploadAsync(
            name: "FailedUpload",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Failed,
            isSlotUpload: true
        );

        var withInactiveRegistrationUpload = await AddPostedReleaseCollectionWithUploadAsync(
            name: "InactiveRegistration",
            hosterRegistration: inactiveRegistration,
            uploadState: UploadState.Completed,
            isSlotUpload: true
        );

        var withReleaseUploadOnly = await AddPostedReleaseCollectionWithUploadAsync(
            name: "ReleaseUploadOnly",
            hosterRegistration: activeRegistration,
            uploadState: UploadState.Completed,
            isSlotUpload: false
        );

        var withoutReleases = AddReleaseCollection("WithoutReleases");
        await DbContext.SaveChangesAsync();

        return new ReleaseCollectionsInEveryState(
            Requeueable: requeueable,
            NeverPosted: neverPosted,
            WithFailedUpload: withFailedUpload,
            WithInactiveRegistrationUpload: withInactiveRegistrationUpload,
            WithReleaseUploadOnly: withReleaseUploadOnly,
            WithoutReleases: withoutReleases
        );
    }

    private async Task<ReleaseCollection> AddPostedReleaseCollectionWithUploadAsync(
        string name,
        HosterRegistration hosterRegistration,
        UploadState uploadState,
        bool isSlotUpload
    )
    {
        var releaseCollection = AddReleaseCollection(name);

        var release = new Release
        {
            Name = $"{name}.E01",
            CreatedAt = UploadedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
            ReleaseCollection = releaseCollection,
        };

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
            CollectionUploadSlot = isSlotUpload
                ? new CollectionUploadSlot
                {
                    ReleaseCollection = releaseCollection,
                    Key = "slot",
                    Name = "Slot",
                }
                : null,
            Name = $"{hosterRegistration.Name} upload",
        };

        DbContext.Releases.Add(release);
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

        return releaseCollection;
    }

    private ReleaseCollection AddReleaseCollection(string name)
    {
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroupId = releaseGroup.Id,
            Key = name.ToLowerInvariant(),
            Name = name,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = UploadedAt,
            UploadsPostedAt = PostedAt,
        };

        DbContext.ReleaseCollections.Add(releaseCollection);

        return releaseCollection;
    }

    private static ReleaseCollectionPostQueueRequeueCandidate CreateCandidate(
        ReleaseCollection releaseCollection,
        bool isPosted,
        bool hasCompletedUpload
    )
    {
        return new ReleaseCollectionPostQueueRequeueCandidate(
            ReleaseCollectionId: releaseCollection.Id,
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

    private sealed record ReleaseCollectionsInEveryState(
        ReleaseCollection Requeueable,
        ReleaseCollection NeverPosted,
        ReleaseCollection WithFailedUpload,
        ReleaseCollection WithInactiveRegistrationUpload,
        ReleaseCollection WithReleaseUploadOnly,
        ReleaseCollection WithoutReleases
    )
    {
        public IReadOnlyList<ReleaseCollection> All =>
            [
                Requeueable,
                NeverPosted,
                WithFailedUpload,
                WithInactiveRegistrationUpload,
                WithReleaseUploadOnly,
                WithoutReleases,
            ];
    }
}
