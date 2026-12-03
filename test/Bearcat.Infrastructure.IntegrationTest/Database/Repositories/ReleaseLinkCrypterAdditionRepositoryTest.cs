using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class ReleaseLinkCrypterAdditionRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private const string FilteredHosterClassName = "FilteredHoster";
    private const string OtherHosterClassName = "OtherHoster";
    private const string Password = "secret";

    private static readonly DateTime CreatedAt = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private ReleaseLinkCrypterAdditionRepository repository = null!;
    private ReleaseGroup releaseGroup = null!;
    private LinkCrypterRegistration linkCrypterRegistration = null!;
    private LinkCrypterRegistration otherLinkCrypterRegistration = null!;
    private HosterRegistration filteredHosterRegistration = null!;
    private HosterRegistration otherHosterRegistration = null!;

    [SetUp]
    public async Task Setup()
    {
        repository = new ReleaseLinkCrypterAdditionRepository(ReadDbContext, DbContext);
        releaseGroup = new ReleaseGroup
        {
            Name = "Link crypter group",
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
    public async Task GetUploadConfigCandidatesAsync_UploadConfigsInEveryState_ReturnsFactsPerSelectedUploadConfig()
    {
        // Arrange
        var eligible = AddRelease("Eligible");
        var eligibleUploadConfigs = new[]
        {
            AddUploadConfig(eligible, filteredHosterRegistration),
            AddUploadConfig(eligible, otherHosterRegistration),
        };

        var withVideo = AddRelease("Video");

        var videoUploadConfig = AddUploadConfig(
            withVideo,
            filteredHosterRegistration,
            UploadSource.VideoFiles
        );

        var withCollectionSlot = AddRelease("CollectionSlot");

        var collectionSlotUploadConfig = AddUploadConfig(
            withCollectionSlot,
            filteredHosterRegistration
        );

        collectionSlotUploadConfig.CollectionUploadSlot = new CollectionUploadSlot
        {
            ReleaseCollection = new ReleaseCollection
            {
                ReleaseGroupId = releaseGroup.Id,
                Key = "collection",
                Name = "Collection",
                CreatedAt = CreatedAt,
            },
            Key = "slot",
            Name = "Slot",
        };

        var withSameScope = AddRelease("SameScope");
        var sameScopeUploadConfig = AddUploadConfig(withSameScope, filteredHosterRegistration);

        sameScopeUploadConfig.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.Release)
        );

        var withOtherScope = AddRelease("OtherScope");
        var otherScopeUploadConfig = AddUploadConfig(withOtherScope, filteredHosterRegistration);

        otherScopeUploadConfig.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.ReleaseAllHosters)
        );

        var withOtherRegistration = AddRelease("OtherRegistration");

        var otherRegistrationUploadConfig = AddUploadConfig(
            withOtherRegistration,
            filteredHosterRegistration
        );

        otherRegistrationUploadConfig.LinkCrypters.Add(
            CreateLinkCrypter(otherLinkCrypterRegistration, LinkCrypterContainerScope.Release)
        );

        var withCollectionScopeOnly = AddRelease("CollectionScopeOnly");

        var collectionScopeOnlyUploadConfig = AddUploadConfig(
            withCollectionScopeOnly,
            filteredHosterRegistration
        );

        collectionScopeOnlyUploadConfig.LinkCrypters.Add(
            CreateLinkCrypter(linkCrypterRegistration, LinkCrypterContainerScope.ReleaseCollection)
        );

        var withoutUploadConfig = AddRelease("WithoutUploadConfig");
        AddUploadConfig(AddRelease("Unselected"), filteredHosterRegistration);
        await DbContext.SaveChangesAsync();

        var releaseIds = new List<int>
        {
            eligible.Id,
            withVideo.Id,
            withCollectionSlot.Id,
            withSameScope.Id,
            withOtherScope.Id,
            withOtherRegistration.Id,
            withCollectionScopeOnly.Id,
            withoutUploadConfig.Id,
        };

        // Act
        var candidates = await repository.GetUploadConfigCandidatesAsync(
            releaseIds: releaseIds,
            request: CreateRequest(
                containerScope: LinkCrypterContainerScope.Release,
                hosterClassName: null
            ),
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates.ShouldBe(
            [
                CreateCandidate(eligibleUploadConfigs[0].Id, eligible.Id),
                CreateCandidate(eligibleUploadConfigs[1].Id, eligible.Id),
                CreateCandidate(videoUploadConfig.Id, withVideo.Id, isVideoUploadSource: true),
                CreateCandidate(
                    collectionSlotUploadConfig.Id,
                    withCollectionSlot.Id,
                    isCollectionSlot: true
                ),
                CreateCandidate(sameScopeUploadConfig.Id, withSameScope.Id, isAlreadyPresent: true),
                CreateCandidate(
                    otherScopeUploadConfig.Id,
                    withOtherScope.Id,
                    isAlreadyPresent: true
                ),
                CreateCandidate(otherRegistrationUploadConfig.Id, withOtherRegistration.Id),
                CreateCandidate(collectionScopeOnlyUploadConfig.Id, withCollectionScopeOnly.Id),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task GetUploadConfigCandidatesAsync_HosterFilter_ReturnsOnlyUploadConfigsOfThatHosterIncludingPools()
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

        var release = AddRelease("Release");

        var registrationUploadConfig = AddUploadConfig(
            release: release,
            hosterRegistration: filteredHosterRegistration
        );

        var poolUploadConfig = AddUploadConfig(release: release, hosterRegistration: null);
        poolUploadConfig.HosterAccountPool = filteredHosterPool;
        AddUploadConfig(release: release, hosterRegistration: otherHosterRegistration);
        await DbContext.SaveChangesAsync();

        var request = CreateRequest(
            containerScope: LinkCrypterContainerScope.Release,
            hosterClassName: FilteredHosterClassName
        );

        // Act
        var uploadConfigCandidates = await repository.GetUploadConfigCandidatesAsync(
            [release.Id],
            request,
            CancellationToken.None
        );

        // Assert
        uploadConfigCandidates
            .Select(candidate => candidate.Id)
            .ShouldBe([registrationUploadConfig.Id, poolUploadConfig.Id], ignoreOrder: true);
    }

    [Test]
    public async Task GetUploadConfigCandidatesAsync_ReleaseAllHostersScope_FlagsEveryUploadConfigOfReleasesWithDifferentAllHostersSettings()
    {
        // Arrange
        var releaseWithoutLinkCrypter = AddRelease("WithoutLinkCrypter");

        var uploadConfigWithoutLinkCrypter = AddUploadConfig(
            releaseWithoutLinkCrypter,
            filteredHosterRegistration
        );

        var releaseWithSameSettings = AddRelease("WithSameSettings");

        var memberWithSameSettings = AddUploadConfig(
            releaseWithSameSettings,
            filteredHosterRegistration
        );

        memberWithSameSettings.LinkCrypters.Add(
            new UploadConfigLinkCrypter
            {
                LinkCrypterRegistration = linkCrypterRegistration,
                ContainerScope = LinkCrypterContainerScope.ReleaseAllHosters,
                Password = Password,
                EnableCaptcha = true,
                EnableContainerDownload = false,
                EnableClickAndLoad = true,
            }
        );

        var newMemberOfReleaseWithSameSettings = AddUploadConfig(
            releaseWithSameSettings,
            otherHosterRegistration
        );

        var releaseWithDifferentSettings = AddRelease("WithDifferentSettings");

        var memberWithDifferentSettings = AddUploadConfig(
            releaseWithDifferentSettings,
            filteredHosterRegistration
        );

        memberWithDifferentSettings.LinkCrypters.Add(
            new UploadConfigLinkCrypter
            {
                LinkCrypterRegistration = linkCrypterRegistration,
                ContainerScope = LinkCrypterContainerScope.ReleaseAllHosters,
                Password = "other password",
                EnableCaptcha = true,
                EnableContainerDownload = false,
                EnableClickAndLoad = true,
            }
        );

        var newMemberOfReleaseWithDifferentSettings = AddUploadConfig(
            releaseWithDifferentSettings,
            otherHosterRegistration
        );

        await DbContext.SaveChangesAsync();

        // Act
        var candidates = await repository.GetUploadConfigCandidatesAsync(
            releaseIds:
            [
                releaseWithoutLinkCrypter.Id,
                releaseWithSameSettings.Id,
                releaseWithDifferentSettings.Id,
            ],
            request: CreateRequest(
                containerScope: LinkCrypterContainerScope.ReleaseAllHosters,
                hosterClassName: null
            ),
            cancellationToken: CancellationToken.None
        );

        // Assert
        candidates.ShouldBe(
            [
                CreateCandidate(uploadConfigWithoutLinkCrypter.Id, releaseWithoutLinkCrypter.Id),
                CreateCandidate(
                    memberWithSameSettings.Id,
                    releaseWithSameSettings.Id,
                    isAlreadyPresent: true
                ),
                CreateCandidate(newMemberOfReleaseWithSameSettings.Id, releaseWithSameSettings.Id),
                CreateCandidate(
                    memberWithDifferentSettings.Id,
                    releaseWithDifferentSettings.Id,
                    isAlreadyPresent: true,
                    hasDifferentAllHostersSettings: true
                ),
                CreateCandidate(
                    newMemberOfReleaseWithDifferentSettings.Id,
                    releaseWithDifferentSettings.Id,
                    hasDifferentAllHostersSettings: true
                ),
            ],
            ignoreOrder: true
        );
    }

    [Test]
    public async Task AddLinkCryptersAsync_LinkCrypters_InsertsAllRows()
    {
        // Arrange
        var release = AddRelease("Release");
        var firstUploadConfig = AddUploadConfig(release, filteredHosterRegistration);
        var secondUploadConfig = AddUploadConfig(release, otherHosterRegistration);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var request = CreateRequest(
            containerScope: LinkCrypterContainerScope.Release,
            hosterClassName: null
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
        var linkCrypters = await ReadDbContext.UploadConfigLinkCrypters.ToListAsync();

        linkCrypters
            .Select(linkCrypter => linkCrypter.UploadConfigId)
            .ShouldBe([firstUploadConfig.Id, secondUploadConfig.Id], ignoreOrder: true);

        linkCrypters.ShouldAllBe(linkCrypter =>
            linkCrypter.LinkCrypterRegistrationId == linkCrypterRegistration.Id
            && linkCrypter.ContainerScope == LinkCrypterContainerScope.Release
            && linkCrypter.Password == Password
            && linkCrypter.EnableCaptcha
            && !linkCrypter.EnableContainerDownload
            && linkCrypter.EnableClickAndLoad
        );
    }

    private ReleaseLinkCrypterAdditionRequest CreateRequest(
        LinkCrypterContainerScope containerScope,
        string? hosterClassName
    )
    {
        return new ReleaseLinkCrypterAdditionRequest(
            LinkCrypterRegistrationId: linkCrypterRegistration.Id,
            ContainerScope: containerScope,
            Password: Password,
            EnableCaptcha: true,
            EnableContainerDownload: false,
            EnableClickAndLoad: true,
            HosterClassName: hosterClassName,
            RequeueAffectedReleases: false
        );
    }

    private Release AddRelease(string name)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = CreatedAt,
            ReleaseType = ReleaseType.Managed,
            ReleaseContentType = ReleaseContentType.Movie,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
            UploadConfigs = [],
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private static UploadConfig AddUploadConfig(
        Release release,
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
                        Name = "Main archive",
                        ArchiveFilesBasePath = "/tmp/archive",
                        ArchiverName = "zip",
                        ArchiveFileSizeMb = 512,
                    }
                    : null,
            HosterRegistration = hosterRegistration,
            Name = $"Upload {release.UploadConfigs.Count + 1}",
            LinkCrypters = [],
        };

        release.UploadConfigs.Add(uploadConfig);

        return uploadConfig;
    }

    private static LinkCrypterAdditionCandidate CreateCandidate(
        int id,
        int releaseId,
        bool isVideoUploadSource = false,
        bool isCollectionSlot = false,
        bool isAlreadyPresent = false,
        bool hasDifferentAllHostersSettings = false
    )
    {
        return new LinkCrypterAdditionCandidate(
            Id: id,
            ReleaseId: releaseId,
            IsVideoUploadSource: isVideoUploadSource,
            IsCollectionSlot: isCollectionSlot,
            IsAlreadyPresent: isAlreadyPresent,
            HasDifferentAllHostersSettings: hasDifferentAllHostersSettings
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
