using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseCollections;

public class ReleaseCollectionLinkCrypterAdditionRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private const string FilteredHosterClassName = "FilteredHoster";
    private const string OtherHosterClassName = "OtherHoster";

    private static readonly DateTime CreatedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private ReleaseCollectionLinkCrypterAdditionRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private LinkCrypterRegistration linkCrypterRegistration = null!;
    private LinkCrypterRegistration otherLinkCrypterRegistration = null!;
    private HosterRegistration filteredHosterRegistration = null!;
    private HosterRegistration otherHosterRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleaseCollectionLinkCrypterAdditionRepository(ReadDbContext, DbContext);

        releaseGroup = new ReleaseGroup
        {
            Name = "Collection link crypter group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        linkCrypterRegistration = CreateLinkCrypterRegistration("New crypter");
        otherLinkCrypterRegistration = CreateLinkCrypterRegistration("Other crypter");
        filteredHosterRegistration = CreateHosterRegistration(FilteredHosterClassName);
        otherHosterRegistration = CreateHosterRegistration(OtherHosterClassName);

        DbContext.AddRange(
            releaseGroup,
            linkCrypterRegistration,
            otherLinkCrypterRegistration,
            filteredHosterRegistration,
            otherHosterRegistration
        );

        await DbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetUploadConfigCandidatesAsync_SlotUploadConfigsInEveryState_ReturnsFactsPerSlotUploadConfig()
    {
        // Arrange
        var firstCollection = AddReleaseCollection("First");
        var firstRelease = AddRelease("First.E01", firstCollection);
        var eligibleSlot = AddSlot(firstCollection, "eligible");

        var eligibleUploadConfig = AddUploadConfig(
            firstRelease,
            eligibleSlot,
            filteredHosterRegistration
        );

        var videoUploadConfig = AddUploadConfig(
            firstRelease,
            eligibleSlot,
            otherHosterRegistration,
            UploadSource.VideoFiles
        );

        var slotWithLinkCrypter = AddSlot(firstCollection, "with-link-crypter");

        var uploadConfigWithLinkCrypter = AddUploadConfig(
            firstRelease,
            slotWithLinkCrypter,
            filteredHosterRegistration
        );

        uploadConfigWithLinkCrypter.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.ReleaseCollection)
        );

        var uploadConfigOfSlotWithLinkCrypter = AddUploadConfig(
            firstRelease,
            slotWithLinkCrypter,
            otherHosterRegistration
        );

        AddUploadConfig(firstRelease, collectionUploadSlot: null, filteredHosterRegistration);

        var secondCollection = AddReleaseCollection("Second");
        var secondRelease = AddRelease("Second.E01", secondCollection);
        var slotWithOtherScopes = AddSlot(secondCollection, "other-scopes");

        var uploadConfigWithOtherScopes = AddUploadConfig(
            secondRelease,
            slotWithOtherScopes,
            filteredHosterRegistration
        );

        uploadConfigWithOtherScopes.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.Release)
        );

        uploadConfigWithOtherScopes.LinkCrypters.Add(
            CreateLinkCrypter(
                otherLinkCrypterRegistration,
                LinkCrypterContainerScope.ReleaseCollection
            )
        );

        var unselectedCollection = AddReleaseCollection("Unselected");

        AddUploadConfig(
            AddRelease("Unselected.E01", unselectedCollection),
            AddSlot(unselectedCollection, "unselected"),
            filteredHosterRegistration
        );

        var collectionWithoutSlots = AddReleaseCollection("WithoutSlots");
        await DbContext.SaveChangesAsync();

        // Act
        var candidates = await repository.GetUploadConfigCandidatesAsync(
            releaseCollectionIds:
            [
                firstCollection.Id,
                secondCollection.Id,
                collectionWithoutSlots.Id,
            ],
            linkCrypterRegistrationId: linkCrypterRegistration.Id,
            hosterClassName: null,
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates.ShouldBe(
            [
                CreateCandidate(eligibleUploadConfig, eligibleSlot),
                CreateCandidate(videoUploadConfig, eligibleSlot, isVideoUploadSource: true),
                CreateCandidate(
                    uploadConfigWithLinkCrypter,
                    slotWithLinkCrypter,
                    uploadSlotHasLinkCrypter: true
                ),
                CreateCandidate(
                    uploadConfigOfSlotWithLinkCrypter,
                    slotWithLinkCrypter,
                    uploadSlotHasLinkCrypter: true
                ),
                CreateCandidate(uploadConfigWithOtherScopes, slotWithOtherScopes),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task GetUploadConfigCandidatesAsync_HosterFilter_ReturnsAllUploadConfigsOfSlotsUsingThatHosterIncludingPools()
    {
        // Arrange
        var filteredHosterPool = new HosterAccountPool
        {
            Name = "Filtered pool",
            HosterClassName = FilteredHosterClassName,
            Members =
            [
                new HosterAccountPoolMember { HosterRegistration = filteredHosterRegistration },
            ],
        };

        var releaseCollection = AddReleaseCollection("Collection");
        var release = AddRelease("Collection.E01", releaseCollection);
        var registrationSlot = AddSlot(releaseCollection, "registration");

        var filteredRegistrationUploadConfig = AddUploadConfig(
            release,
            registrationSlot,
            filteredHosterRegistration
        );

        var otherRegistrationUploadConfig = AddUploadConfig(
            release,
            registrationSlot,
            otherHosterRegistration
        );

        var poolSlot = AddSlot(releaseCollection, "pool");
        var poolUploadConfig = AddUploadConfig(release, poolSlot, hosterRegistration: null);
        poolUploadConfig.HosterAccountPool = filteredHosterPool;
        AddUploadConfig(release, AddSlot(releaseCollection, "other"), otherHosterRegistration);
        await DbContext.SaveChangesAsync();

        // Act
        var candidates = await repository.GetUploadConfigCandidatesAsync(
            releaseCollectionIds: [releaseCollection.Id],
            linkCrypterRegistrationId: linkCrypterRegistration.Id,
            hosterClassName: FilteredHosterClassName,
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates
            .Select(candidate => candidate.UploadConfigId)
            .ShouldBe(
                [
                    filteredRegistrationUploadConfig.Id,
                    otherRegistrationUploadConfig.Id,
                    poolUploadConfig.Id,
                ],
                ignoreOrder: true
            );
    }

    [Test]
    public async Task AddLinkCryptersAsync_UploadConfigWithSameRegistrationForOtherScope_InsertsReleaseCollectionRows()
    {
        // Arrange
        var releaseCollection = AddReleaseCollection("Collection");
        var release = AddRelease("Collection.E01", releaseCollection);
        var slot = AddSlot(releaseCollection, "slot");
        var firstUploadConfig = AddUploadConfig(release, slot, filteredHosterRegistration);
        var secondUploadConfig = AddUploadConfig(release, slot, otherHosterRegistration);

        secondUploadConfig.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.Release)
        );

        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var request = new ReleaseCollectionLinkCrypterAdditionRequest(
            LinkCrypterRegistrationId: linkCrypterRegistration.Id,
            Password: " secret ",
            EnableCaptcha: true,
            EnableContainerDownload: false,
            EnableClickAndLoad: true,
            HosterClassName: null,
            RequeueAffectedReleaseCollections: false
        );

        // Act
        await repository.AddLinkCryptersAsync(
            uploadConfigLinkCrypters:
            [
                request.CreateUploadConfigLinkCrypter(firstUploadConfig.Id),
                request.CreateUploadConfigLinkCrypter(secondUploadConfig.Id),
            ],
            cancellationToken: CancellationToken.None
        );

        // Assert
        var collectionLinkCrypters = await ReadDbContext
            .UploadConfigLinkCrypters.Where(linkCrypter =>
                linkCrypter.ContainerScope == LinkCrypterContainerScope.ReleaseCollection
            )
            .ToListAsync();

        collectionLinkCrypters
            .Select(linkCrypter => linkCrypter.UploadConfigId)
            .ShouldBe([firstUploadConfig.Id, secondUploadConfig.Id], ignoreOrder: true);

        collectionLinkCrypters.ShouldAllBe(linkCrypter =>
            linkCrypter.LinkCrypterRegistrationId == linkCrypterRegistration.Id
            && linkCrypter.Password == "secret"
            && linkCrypter.EnableCaptcha
            && !linkCrypter.EnableContainerDownload
            && linkCrypter.EnableClickAndLoad
        );

        (await ReadDbContext.UploadConfigLinkCrypters.CountAsync()).ShouldBe(3);
    }

    private ReleaseCollection AddReleaseCollection(string name)
    {
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroupId = releaseGroup.Id,
            Key = name.ToLowerInvariant(),
            Name = name,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = CreatedAt,
        };

        DbContext.ReleaseCollections.Add(releaseCollection);

        return releaseCollection;
    }

    private Release AddRelease(string name, ReleaseCollection releaseCollection)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = CreatedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
            ReleaseCollection = releaseCollection,
            UploadConfigs = [],
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private static CollectionUploadSlot AddSlot(ReleaseCollection releaseCollection, string key)
    {
        var slot = new CollectionUploadSlot
        {
            ReleaseCollection = releaseCollection,
            Key = key,
            Name = key,
        };

        releaseCollection.UploadSlots.Add(slot);

        return slot;
    }

    private static UploadConfig AddUploadConfig(
        Release release,
        CollectionUploadSlot? collectionUploadSlot,
        HosterRegistration? hosterRegistration,
        UploadSource uploadSource = UploadSource.ArchiveFiles
    )
    {
        var uploadConfig = new UploadConfig
        {
            UploadSource = uploadSource,
            Release = release,
            ArchiveConfig =
                uploadSource == UploadSource.ArchiveFiles
                    ? new ArchiveConfig
                    {
                        Release = release,
                        Name = $"Archive {release.UploadConfigs.Count + 1}",
                        ArchiveFilesBasePath = "/tmp/archive",
                        ArchiverName = "zip",
                        ArchiveFileSizeMb = 512,
                    }
                    : null,
            HosterRegistration = hosterRegistration,
            CollectionUploadSlot = collectionUploadSlot,
            Name = $"Upload {release.UploadConfigs.Count + 1}",
            LinkCrypters = [],
        };

        release.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    private static CollectionLinkCrypterAdditionCandidate CreateCandidate(
        UploadConfig uploadConfig,
        CollectionUploadSlot collectionUploadSlot,
        bool isVideoUploadSource = false,
        bool uploadSlotHasLinkCrypter = false
    )
    {
        return new CollectionLinkCrypterAdditionCandidate(
            UploadConfigId: uploadConfig.Id,
            CollectionUploadSlotId: collectionUploadSlot.Id,
            ReleaseCollectionId: collectionUploadSlot.ReleaseCollection.Id,
            IsVideoUploadSource: isVideoUploadSource,
            UploadSlotHasLinkCrypter: uploadSlotHasLinkCrypter
        );
    }

    private static UploadConfigLinkCrypter CreateLinkCrypter(
        LinkCrypterRegistration registration,
        LinkCrypterContainerScope containerScope
    )
    {
        return new UploadConfigLinkCrypter
        {
            LinkCrypterRegistration = registration,
            ContainerScope = containerScope,
        };
    }

    private static LinkCrypterRegistration CreateLinkCrypterRegistration(string name)
    {
        return new LinkCrypterRegistration
        {
            Name = name,
            LinkCrypterClassName = "FileCrypt",
            SerializedConfig = "{}",
            IsActive = true,
        };
    }

    private static HosterRegistration CreateHosterRegistration(string hosterClassName)
    {
        return new HosterRegistration
        {
            Name = hosterClassName,
            SerializedConfig = "{}",
            HosterClassName = hosterClassName,
            IsActive = true,
        };
    }
}
