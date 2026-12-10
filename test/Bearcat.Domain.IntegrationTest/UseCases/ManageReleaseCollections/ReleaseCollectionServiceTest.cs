using Bearcat.Abstractions.ImageHoster.Results;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Abstractions.MediaMetadataDatabase;
using Bearcat.Domain.Entities;
using Bearcat.Domain.IntegrationTest.Shared.UploadSources;
using Bearcat.Domain.Shared.CollectionAssignment;
using Bearcat.Domain.UseCases.ManageLinkCrypterContainers;
using Bearcat.Domain.UseCases.ManageLinkCrypterContainers.MultiUploadContainers;
using Bearcat.Domain.UseCases.ManageNotifications;
using Bearcat.Domain.UseCases.ManageReleaseCollections;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Exceptions;
using Bearcat.Domain.UseCases.ManageUploadConfigs.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.Infrastructure.Security;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.IntegrationTest.UseCases.ManageReleaseCollections;

public class ReleaseCollectionServiceTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private ReleaseCollectionRepository repository = null!;
    private ReleaseCollectionService service = null!;

    [SetUp]
    public void Setup()
    {
        repository = new ReleaseCollectionRepository(
            DbContext,
            DbContext,
            Mock.Of<IMediaMetadataDatabaseFactory>()
        );
        service = new ReleaseCollectionService(
            repository,
            new CollectionLinkCrypterContainerService(
                new LinkCrypterContainerCreationWriteRepository(DbContext),
                NullLogger<CollectionLinkCrypterContainerService>.Instance,
                new MultiUploadLinkCrypterContainerService(
                    new LinkCrypterContainerCreationWriteRepository(DbContext),
                    new LinkCrypterCallService(
                        new Mock<ILinkCrypterFactory>().Object,
                        NoOpSecretProtector.Instance
                    ),
                    CreateTimeProvider(),
                    new NotificationService(
                        repository: new NotificationRepository(DbContext),
                        timeProvider: CreateTimeProvider(),
                        configurationProvider: CreateNotificationConfigurationProvider()
                    ),
                    NullLogger<MultiUploadLinkCrypterContainerService>.Instance
                )
            ),
            TestUploadSourceValidator.Create(DbContext),
            CreateTimeProvider()
        );
    }

    [Test]
    public async Task CreateAsync_ValidData_PersistsCollection()
    {
        // Arrange
        var releaseGroup = new ReleaseGroup
        {
            Name = "Series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        DbContext.ReleaseGroups.Add(releaseGroup);
        await DbContext.SaveChangesAsync();

        // Act
        var id = await service.CreateAsync(
            "  Hostage S01  ",
            "hostage.s01",
            ReleaseContentType.TvShowEpisode,
            releaseGroup.Id
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var collection = await DbContext.ReleaseCollections.FindAsync(id);

        collection.ShouldNotBeNull();
        collection.Name.ShouldBe("Hostage S01");
        collection.Key.ShouldBe("hostage.s01");
        collection.ReleaseContentType.ShouldBe(ReleaseContentType.TvShowEpisode);
        collection.ReleaseGroupId.ShouldBe(releaseGroup.Id);
    }

    [Test]
    public async Task CreateAsync_NameUsedByCollectionOfOtherReleaseGroupIgnoringCase_Throws()
    {
        // Arrange
        var otherReleaseGroup = new ReleaseGroup
        {
            Name = "Other series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        var releaseGroup = new ReleaseGroup
        {
            Name = "Series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        DbContext.ReleaseGroups.Add(releaseGroup);
        DbContext.ReleaseCollections.Add(
            new ReleaseCollection
            {
                ReleaseGroup = otherReleaseGroup,
                Key = "hostage.s01",
                Name = "Hostage S01",
                CreatedAt = DateTime.UtcNow,
            }
        );
        await DbContext.SaveChangesAsync();

        // Act
        var act = () =>
            service.CreateAsync(
                name: "  HOSTAGE s01  ",
                key: "hostage.s01.other",
                releaseContentType: ReleaseContentType.TvShowEpisode,
                releaseGroupId: releaseGroup.Id
            );

        // Assert
        await act.ShouldThrowAsync<ReleaseCollectionNameAlreadyExistsException>();
    }

    [Test]
    public async Task DeleteAsync_CollectionHasReleases_ThrowsAndKeepsCollection()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");

        // Act
        var act = () => service.DeleteAsync(seed.CollectionId);

        // Assert
        await act.ShouldThrowAsync<InvalidOperationException>();

        DbContext.ChangeTracker.Clear();
        var exists = await DbContext.ReleaseCollections.AnyAsync(c => c.Id == seed.CollectionId);

        exists.ShouldBeTrue();
    }

    [Test]
    public async Task GetDetailAsync_ReleasesWithDifferentUploadStates_ReportsHasUploadConfigsWaitingForInitialUpload()
    {
        // Arrange
        var releaseGroup = new ReleaseGroup
        {
            Name = "Series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        var collectionWithWaitingUpload = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = "waiting.s01",
            Name = "Waiting S01",
            CreatedAt = DateTime.UtcNow,
        };
        var collectionWithoutWaitingUpload = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = "done.s01",
            Name = "Done S01",
            CreatedAt = DateTime.UtcNow,
        };
        var activeHoster = new HosterRegistration
        {
            Name = "Active hoster",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };
        var inactiveHoster = new HosterRegistration
        {
            Name = "Inactive hoster",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = false,
        };

        var waitingRelease = new Release
        {
            Name = "Waiting.S01E01",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/waiting-e01",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = collectionWithWaitingUpload,
        };
        var alreadyUploadedRelease = new Release
        {
            Name = "Waiting.S01E02",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/waiting-e02",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = collectionWithWaitingUpload,
        };
        var inactiveHosterRelease = new Release
        {
            Name = "Done.S01E01",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/done-e01",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = collectionWithoutWaitingUpload,
        };

        var waitingUploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.VideoFiles,
            Release = waitingRelease,
            HosterRegistration = activeHoster,
            Name = "Waiting upload",
        };
        var alreadyUploadedConfig = new UploadConfig
        {
            UploadSource = UploadSource.VideoFiles,
            Release = alreadyUploadedRelease,
            HosterRegistration = activeHoster,
            Name = "Existing upload",
            Uploads =
            [
                new Upload
                {
                    HosterRegistration = activeHoster,
                    CreatedAt = DateTime.UtcNow,
                    UploadState = UploadState.Pending,
                    OnlineState = OnlineState.Unknown,
                    ErrorMessages = [],
                },
            ],
        };
        var inactiveHosterConfig = new UploadConfig
        {
            UploadSource = UploadSource.VideoFiles,
            Release = inactiveHosterRelease,
            HosterRegistration = inactiveHoster,
            Name = "Inactive hoster upload",
        };

        DbContext.AddRange(waitingUploadConfig, alreadyUploadedConfig, inactiveHosterConfig);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        var waitingDetail = await repository.GetDetailAsync(collectionWithWaitingUpload.Id);
        var doneDetail = await repository.GetDetailAsync(collectionWithoutWaitingUpload.Id);

        // Assert
        waitingDetail.ShouldNotBeNull();
        waitingDetail.HasUploadConfigsWaitingForInitialUpload.ShouldBeTrue();
        waitingDetail
            .Releases.Single(r => r.ReleaseId == waitingRelease.Id)
            .HasUploadConfigsWaitingForInitialUpload.ShouldBeTrue();
        waitingDetail
            .Releases.Single(r => r.ReleaseId == alreadyUploadedRelease.Id)
            .HasUploadConfigsWaitingForInitialUpload.ShouldBeFalse();

        doneDetail.ShouldNotBeNull();
        doneDetail.HasUploadConfigsWaitingForInitialUpload.ShouldBeFalse();
        doneDetail
            .Releases.Single(r => r.ReleaseId == inactiveHosterRelease.Id)
            .HasUploadConfigsWaitingForInitialUpload.ShouldBeFalse();
    }

    [Test]
    public async Task UpdateMetadataAsync_CoverUrlChanged_UpdatesMetadataAndRemovesCompletedImageUploads()
    {
        // Arrange
        var collection = new ReleaseCollection
        {
            ReleaseGroup = new ReleaseGroup
            {
                Name = "Series",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
            Key = "hostage.s01",
            Name = "Hostage S01",
            CreatedAt = DateTime.UtcNow,
            Metadata = new ReleaseCollectionMetadata
            {
                MetadataDatabaseClassName = "TvdbMetadataDatabase",
                Title = "Hostage",
                CoverUrl = "https://artworks.example/old.jpg",
            },
        };
        var imageUploadConfig = new ImageUploadConfig
        {
            ReleaseCollection = collection,
            ImageHosterRegistration = new ImageHosterRegistration
            {
                Name = "PiXhost",
                ImageHosterClassName = "PiXhost",
                SerializedConfig = "{}",
                IsActive = true,
            },
            Name = "Cover",
        };
        var completedUpload = new ImageUpload
        {
            ImageUploadConfig = imageUploadConfig,
            CreatedAt = DateTime.UtcNow,
            UploadedAt = DateTime.UtcNow,
            UploadState = UploadState.Completed,
            ImageUrls =
            [
                new ImageUploadUrl
                {
                    ImageSize = ImageSize.Full,
                    Url = "https://pixhost.example/old.jpg",
                },
            ],
        };
        var failedUpload = new ImageUpload
        {
            ImageUploadConfig = imageUploadConfig,
            CreatedAt = DateTime.UtcNow,
            UploadState = UploadState.Failed,
            ErrorMessages = ["Timeout"],
        };
        DbContext.AddRange(collection, imageUploadConfig, completedUpload, failedUpload);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        await service.UpdateMetadataAsync(
            collection.Id,
            new EditCollectionMetadataData(
                Title: " Hostage (2025) ",
                CoverUrl: "https://artworks.example/new.jpg",
                Description: "Hostage drama",
                MetadataDatabaseUrl: null
            )
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var metadata = await DbContext.ReleaseCollectionMetadata.SingleAsync();
        metadata.ReleaseCollectionId.ShouldBe(collection.Id);
        metadata.MetadataDatabaseClassName.ShouldBe("TvdbMetadataDatabase");
        metadata.Title.ShouldBe("Hostage (2025)");
        metadata.CoverUrl.ShouldBe("https://artworks.example/new.jpg");
        metadata.Description.ShouldBe("Hostage drama");
        metadata.MetadataDatabaseUrl.ShouldBeNull();

        var remainingUpload = await DbContext.ImageUploads.SingleAsync();
        remainingUpload.Id.ShouldBe(failedUpload.Id);
        remainingUpload.ErrorMessages.ShouldBe(["Timeout"]);
        (await DbContext.ImageUploadUrls.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task CreateUploadSlotAsync_ValidData_CreatesSlotWithUploadConfigPerRelease()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");
        var hosterRegistration = new HosterRegistration
        {
            Name = "Rapidgator",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };
        DbContext.HosterRegistrations.Add(hosterRegistration);
        await DbContext.SaveChangesAsync();

        // Act
        var slotId = await service.CreateUploadSlotAsync(
            releaseCollectionId: seed.CollectionId,
            name: "  Rapidgator  ",
            uploadTarget: UploadTarget.CreateForHosterRegistration(hosterRegistration.Id),
            archiveConfigName: "Main",
            premiumOnlyDownload: false,
            isRequired: true,
            passwordPolicy: CollectionUploadSlotPasswordPolicy.Ignore,
            expectedArchivePassword: null
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var slot = await DbContext
            .CollectionUploadSlots.Include(s => s.UploadConfigs)
            .SingleAsync(s => s.Id == slotId);

        slot.Key.ShouldBe("rapidgator");
        slot.Name.ShouldBe("Rapidgator");
        slot.PasswordPolicy.ShouldBe(CollectionUploadSlotPasswordPolicy.Ignore);
        slot.ExpectedArchivePassword.ShouldBeNull();
        slot.UploadConfigs.Count.ShouldBe(seed.ReleaseIds.Count);
        slot.UploadConfigs.ShouldAllBe(uc =>
            uc.Name == "Rapidgator"
            && uc.HosterRegistrationId == hosterRegistration.Id
            && !uc.PremiumOnlyDownload
        );
    }

    [Test]
    public async Task CreateUploadSlotAsync_MustEqualExpectedValue_PersistsExpectedPassword()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");
        var hosterRegistration = new HosterRegistration
        {
            Name = "Rapidgator",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };
        DbContext.HosterRegistrations.Add(hosterRegistration);
        await DbContext.SaveChangesAsync();

        // Act
        var slotId = await service.CreateUploadSlotAsync(
            seed.CollectionId,
            "Rapidgator",
            UploadTarget.CreateForHosterRegistration(hosterRegistration.Id),
            "Main",
            premiumOnlyDownload: false,
            isRequired: true,
            CollectionUploadSlotPasswordPolicy.MustEqualExpectedValue,
            expectedArchivePassword: "s3cr3t"
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var slot = await DbContext.CollectionUploadSlots.FindAsync(slotId);

        slot!.PasswordPolicy.ShouldBe(CollectionUploadSlotPasswordPolicy.MustEqualExpectedValue);
        slot.ExpectedArchivePassword.ShouldBe("s3cr3t");
    }

    [Test]
    public async Task CreateUploadSlotAsync_DuplicateSlotKey_Throws()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");
        var hosterRegistration = new HosterRegistration
        {
            Name = "Rapidgator",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };
        DbContext.HosterRegistrations.Add(hosterRegistration);
        var existingSlot = new CollectionUploadSlot
        {
            ReleaseCollectionId = seed.CollectionId,
            Key = "rapidgator",
            Name = "Rapidgator",
            PasswordPolicy = CollectionUploadSlotPasswordPolicy.Ignore,
        };
        DbContext.CollectionUploadSlots.Add(existingSlot);
        await DbContext.SaveChangesAsync();

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() =>
            service.CreateUploadSlotAsync(
                seed.CollectionId,
                "Rapidgator",
                UploadTarget.CreateForHosterRegistration(hosterRegistration.Id),
                "Main",
                false,
                true,
                CollectionUploadSlotPasswordPolicy.Ignore,
                null
            )
        );
    }

    [Test]
    public async Task CreateUploadSlotAsync_ArchiveConfigMissingFromRelease_Throws()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");
        var hosterRegistration = new HosterRegistration
        {
            Name = "Rapidgator",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };
        DbContext.HosterRegistrations.Add(hosterRegistration);
        await DbContext.SaveChangesAsync();

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() =>
            service.CreateUploadSlotAsync(
                seed.CollectionId,
                "Rapidgator",
                UploadTarget.CreateForHosterRegistration(hosterRegistration.Id),
                "WrongArchiveName",
                false,
                true,
                CollectionUploadSlotPasswordPolicy.Ignore,
                null
            )
        );
    }

    [Test]
    public async Task DeleteUploadSlotAsync_SlotExists_RemovesSlotAndUploadConfigs()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync();

        // Act
        await service.DeleteUploadSlotAsync(seed.CollectionUploadSlotId);

        // Assert
        DbContext.ChangeTracker.Clear();
        var slotExists = await DbContext.CollectionUploadSlots.AnyAsync(s =>
            s.Id == seed.CollectionUploadSlotId
        );
        var uploadConfigsExist = await DbContext.UploadConfigs.AnyAsync(uc =>
            uc.CollectionUploadSlotId == seed.CollectionUploadSlotId
        );

        slotExists.ShouldBeFalse();
        uploadConfigsExist.ShouldBeFalse();
    }

    [Test]
    public async Task UpdateSharedLinkCryptersAsync_CollectionSlotHasMultipleUploadConfigs_SyncsSettingsToAllUploadConfigs()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync();

        // Act
        await service.UpdateSharedLinkCryptersAsync(
            seed.CollectionUploadSlotId,
            [
                new CollectionUploadSlotLinkCrypterSettings(
                    seed.LinkCrypterRegistrationId,
                    "secret",
                    EnableCaptcha: false,
                    EnableContainerDownload: true,
                    EnableClickAndLoad: false
                ),
            ],
            CancellationToken.None
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var linkCrypters = await DbContext
            .UploadConfigLinkCrypters.Where(linkCrypter =>
                linkCrypter.UploadConfig.CollectionUploadSlotId == seed.CollectionUploadSlotId
            )
            .OrderBy(linkCrypter => linkCrypter.UploadConfig.Name)
            .ToListAsync();

        linkCrypters.Count.ShouldBe(2);
        linkCrypters.ShouldAllBe(linkCrypter =>
            linkCrypter.LinkCrypterRegistrationId == seed.LinkCrypterRegistrationId
            && linkCrypter.ContainerScope == LinkCrypterContainerScope.ReleaseCollection
            && linkCrypter.Password == "secret"
            && !linkCrypter.EnableCaptcha
            && linkCrypter.EnableContainerDownload
            && !linkCrypter.EnableClickAndLoad
        );

        await service.UpdateSharedLinkCryptersAsync(
            seed.CollectionUploadSlotId,
            [
                new CollectionUploadSlotLinkCrypterSettings(
                    seed.LinkCrypterRegistrationId,
                    "changed",
                    EnableCaptcha: true,
                    EnableContainerDownload: false,
                    EnableClickAndLoad: true
                ),
            ],
            CancellationToken.None
        );

        DbContext.ChangeTracker.Clear();
        var updatedLinkCrypters = await DbContext.UploadConfigLinkCrypters.ToListAsync();

        updatedLinkCrypters.Count.ShouldBe(2);
        updatedLinkCrypters.ShouldAllBe(linkCrypter =>
            linkCrypter.Password == "changed"
            && linkCrypter.EnableCaptcha
            && !linkCrypter.EnableContainerDownload
            && linkCrypter.EnableClickAndLoad
        );

        await service.UpdateSharedLinkCryptersAsync(
            seed.CollectionUploadSlotId,
            [],
            CancellationToken.None
        );

        DbContext.ChangeTracker.Clear();
        var hasSharedLinkCrypters = await DbContext.UploadConfigLinkCrypters.AnyAsync();

        hasSharedLinkCrypters.ShouldBeFalse();
    }

    [Test]
    public async Task AssignFromTemplateAsync_ExistingCollectionHasSlotSettings_AppliesCollectionSettingsToNewRelease()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync(
            "collection-secret",
            enableCaptcha: false,
            enableContainerDownload: true,
            enableClickAndLoad: false
        );
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseGroupId = seed.ReleaseGroupId,
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
            UploadConfigTemplates =
            [
                new UploadConfigTemplate
                {
                    UploadSource = UploadSource.ArchiveFiles,
                    CollectionUploadSlotKey = "rapidgator",
                    LinkCrypterTemplates =
                    [
                        new UploadConfigLinkCrypterTemplate
                        {
                            LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
                            ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
                            Password = "template-secret",
                            EnableCaptcha = true,
                            EnableContainerDownload = false,
                            EnableClickAndLoad = true,
                        },
                    ],
                },
            ],
        };
        var release = new Release
        {
            Name = "Hostage.S01E02.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            UploadConfigs =
            [
                new UploadConfig
                {
                    UploadSource = UploadSource.ArchiveFiles,
                    LinkCrypters =
                    [
                        new UploadConfigLinkCrypter
                        {
                            LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
                            ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
                            Password = "template-secret",
                            EnableCaptcha = true,
                            EnableContainerDownload = false,
                            EnableClickAndLoad = true,
                            LinkCrypterContainers = [],
                        },
                    ],
                },
            ],
        };
        var assignmentService = new ReleaseCollectionAssignmentService(
            repository,
            CreateTimeProvider()
        );

        // Act
        await assignmentService.AssignFromTemplateAsync(
            release,
            releaseTemplate,
            [
                new ReleaseUploadConfigMatch(
                    releaseTemplate.UploadConfigTemplates.Single(),
                    release.UploadConfigs.Single()
                ),
            ],
            CancellationToken.None
        );

        // Assert
        var linkCrypter = release.UploadConfigs.Single().LinkCrypters.Single();

        release.ReleaseCollection.ShouldNotBeNull();
        release.UploadConfigs.Single().CollectionUploadSlot.ShouldNotBeNull();
        linkCrypter.Password.ShouldBe("collection-secret");
        linkCrypter.EnableCaptcha.ShouldBeFalse();
        linkCrypter.EnableContainerDownload.ShouldBeTrue();
        linkCrypter.EnableClickAndLoad.ShouldBeFalse();
    }

    [Test]
    public async Task AssignFromTemplateAsync_UploadConfigHasReleaseAndCollectionLinkCrypterOfSameRegistration_KeepsReleaseLinkCrypter()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync("collection-secret");
        var releaseTemplate = new ReleaseTemplate
        {
            ReleaseGroupId = seed.ReleaseGroupId,
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
            UploadConfigTemplates =
            [
                new UploadConfigTemplate
                {
                    UploadSource = UploadSource.ArchiveFiles,
                    CollectionUploadSlotKey = "rapidgator",
                },
            ],
        };
        var release = new Release
        {
            Name = "Hostage.S01E02.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            UploadConfigs =
            [
                new UploadConfig
                {
                    UploadSource = UploadSource.ArchiveFiles,
                    LinkCrypters =
                    [
                        new UploadConfigLinkCrypter
                        {
                            LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
                            ContainerScope = LinkCrypterContainerScope.Release,
                            Password = "release-secret",
                            LinkCrypterContainers = [],
                        },
                        new UploadConfigLinkCrypter
                        {
                            LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
                            ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
                            Password = "template-secret",
                            LinkCrypterContainers = [],
                        },
                    ],
                },
            ],
        };
        var assignmentService = new ReleaseCollectionAssignmentService(
            repository,
            CreateTimeProvider()
        );

        // Act
        await assignmentService.AssignFromTemplateAsync(
            release,
            releaseTemplate,
            [
                new ReleaseUploadConfigMatch(
                    releaseTemplate.UploadConfigTemplates.Single(),
                    release.UploadConfigs.Single()
                ),
            ],
            CancellationToken.None
        );

        // Assert
        var linkCrypters = release.UploadConfigs.Single().LinkCrypters;

        linkCrypters.Count.ShouldBe(2);
        linkCrypters
            .Single(linkCrypter => linkCrypter.ContainerScope == LinkCrypterContainerScope.Release)
            .Password.ShouldBe("release-secret");
        linkCrypters
            .Single(linkCrypter =>
                linkCrypter.ContainerScope == LinkCrypterContainerScope.ReleaseCollection
            )
            .Password.ShouldBe("collection-secret");
    }

    [Test]
    public async Task AddReleaseAsync_CollectionHasSlots_CreatesUploadConfigsForNewRelease()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync();
        var releaseGroup = await DbContext.ReleaseGroups.FindAsync(seed.ReleaseGroupId);
        var newRelease = new Release
        {
            Name = "Episode 3",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/e03",
            ReleaseGroup = releaseGroup!,
        };
        var archiveConfig = new ArchiveConfig
        {
            Release = newRelease,
            Name = "Episode 1 archive",
            ArchiveFilesBasePath = "/tmp/archive",
            ArchiverName = "rar",
            ArchiveNamePrefix = "e03",
            ArchiveFileSizeMb = 512,
        };
        DbContext.ArchiveConfigs.Add(archiveConfig);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        await service.AddReleaseAsync(seed.ReleaseCollectionId, newRelease.Id);

        // Assert
        DbContext.ChangeTracker.Clear();
        var slotUploadConfigs = await DbContext
            .UploadConfigs.Where(uc =>
                uc.ReleaseId == newRelease.Id
                && uc.CollectionUploadSlotId == seed.CollectionUploadSlotId
            )
            .ToListAsync();

        slotUploadConfigs.Count.ShouldBe(1);
    }

    [Test]
    [TestCase("Episode 1 archive")]
    [TestCase("Other archive")]
    public async Task AddReleaseAsync_ReleaseAlreadyUploadedToHosterOfSlot_MovesExistingUploadsIntoSlot(
        string archiveConfigName
    )
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync(
            linkCrypterPassword: "collection-password",
            enableCaptcha: false
        );
        var upload = await AddUploadedReleaseAsync(seed, archiveConfigName);
        DbContext.ChangeTracker.Clear();

        // Act
        await service.AddReleaseAsync(seed.ReleaseCollectionId, upload.UploadConfig.ReleaseId);

        // Assert
        DbContext.ChangeTracker.Clear();
        var uploadConfig = await DbContext
            .UploadConfigs.Include(uc => uc.LinkCrypters)
            .SingleAsync(uc => uc.ReleaseId == upload.UploadConfig.ReleaseId);
        uploadConfig.Id.ShouldBe(upload.UploadConfigId);
        uploadConfig.CollectionUploadSlotId.ShouldBe(seed.CollectionUploadSlotId);

        uploadConfig
            .LinkCrypters.Single(linkCrypter =>
                linkCrypter.ContainerScope == LinkCrypterContainerScope.Release
            )
            .Password.ShouldBe("release-password");

        var collectionLinkCrypter = uploadConfig.LinkCrypters.Single(linkCrypter =>
            linkCrypter.ContainerScope == LinkCrypterContainerScope.ReleaseCollection
        );
        collectionLinkCrypter.Password.ShouldBe("collection-password");
        collectionLinkCrypter.EnableCaptcha.ShouldBeFalse();

        var uploadsWithMissingContainers = await new LinkCrypterContainerCreationWriteRepository(
            DbContext
        ).GetUploadsWithMissingLinkCrypterContainersAsync(CancellationToken.None);
        uploadsWithMissingContainers.ShouldContain(u => u.Id == upload.Id);
    }

    [Test]
    public async Task AddReleaseAsync_OnlySecondSlotHasSameArchiveConfigName_MovesExistingUploadsIntoSecondSlot()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync();
        var upload = await AddUploadedReleaseAsync(seed, "Second slot archive");
        var secondSlot = new CollectionUploadSlot
        {
            ReleaseCollectionId = seed.ReleaseCollectionId,
            Key = "second-slot",
            Name = "Second slot",
            PasswordPolicy = CollectionUploadSlotPasswordPolicy.Ignore,
        };
        var episode = await DbContext.Releases.SingleAsync(r => r.Name == "Episode 1");
        DbContext.UploadConfigs.Add(
            new UploadConfig
            {
                UploadSource = UploadSource.ArchiveFiles,
                Release = episode,
                ArchiveConfig = new ArchiveConfig
                {
                    Release = episode,
                    Name = "Second slot archive",
                    ArchiveFilesBasePath = "/tmp/archive",
                    ArchiverName = "rar",
                    ArchiveFileSizeMb = 512,
                },
                HosterRegistrationId = upload.UploadConfig.HosterRegistrationId,
                CollectionUploadSlot = secondSlot,
                Name = "Second slot upload",
                LinkCrypters = [],
            }
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        await service.AddReleaseAsync(seed.ReleaseCollectionId, upload.UploadConfig.ReleaseId);

        // Assert
        DbContext.ChangeTracker.Clear();
        var uploadConfig = await DbContext.UploadConfigs.SingleAsync(uc =>
            uc.ReleaseId == upload.UploadConfig.ReleaseId
        );
        uploadConfig.CollectionUploadSlotId.ShouldBe(secondSlot.Id);
    }

    [Test]
    [TestCase(UploadState.Completed, true)]
    [TestCase(UploadState.Pending, false)]
    public async Task RemoveReleaseAsync_ReleaseInCollection_KeepsOnlyUploadConfigsWithCompletedUploads(
        UploadState uploadState,
        bool keepsUploadConfig
    )
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync(
            linkCrypterPassword: "collection-password"
        );
        var slotUploadConfig = await DbContext
            .UploadConfigs.Where(uc => uc.CollectionUploadSlotId == seed.CollectionUploadSlotId)
            .OrderBy(uc => uc.Id)
            .FirstAsync();
        DbContext.Uploads.Add(
            new Upload
            {
                UploadConfig = slotUploadConfig,
                UploadState = uploadState,
                OnlineState = OnlineState.Online,
                CreatedAt = DateTime.UtcNow,
            }
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        await service.RemoveReleaseAsync(seed.ReleaseCollectionId, slotUploadConfig.ReleaseId);

        // Assert
        DbContext.ChangeTracker.Clear();
        var release = await DbContext.Releases.FindAsync(slotUploadConfig.ReleaseId);
        release!.ReleaseCollectionId.ShouldBeNull();

        var uploadConfigs = await DbContext
            .UploadConfigs.Include(uc => uc.LinkCrypters)
            .Include(uc => uc.Uploads)
            .Where(uc => uc.ReleaseId == slotUploadConfig.ReleaseId)
            .ToListAsync();
        uploadConfigs.Count.ShouldBe(keepsUploadConfig ? 1 : 0);
        uploadConfigs.ShouldAllBe(uc => uc.CollectionUploadSlotId == null);
        uploadConfigs.ShouldAllBe(uc => uc.LinkCrypters.Count == 0);
        uploadConfigs.ShouldAllBe(uc => uc.Uploads.Count == 1);
    }

    [Test]
    public async Task RemoveReleaseAsync_LastReleaseOfSlot_KeepsLinkCrypterContainer()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithUploadSlotAsync(
            linkCrypterPassword: "collection-password"
        );

        var releaseIds = await DbContext
            .UploadConfigs.Where(uc => uc.CollectionUploadSlotId == seed.CollectionUploadSlotId)
            .Select(uc => uc.ReleaseId)
            .ToListAsync();

        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.ReleaseCollection,
            CollectionUploadSlotId = seed.CollectionUploadSlotId,
            LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
            ContainerUrl = "https://crypter.example/container",
            State = LinkCrypterContainerState.Created,
            CreatedAt = DateTime.UtcNow,
        };

        DbContext.LinkCrypterContainers.Add(container);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act
        foreach (var releaseId in releaseIds)
        {
            await service.RemoveReleaseAsync(seed.ReleaseCollectionId, releaseId);
        }

        // Assert
        DbContext.ChangeTracker.Clear();
        (await DbContext.LinkCrypterContainers.AnyAsync(c => c.Id == container.Id)).ShouldBeTrue();
    }

    [Test]
    public async Task RemoveReleaseAsync_ReleaseNotInCollection_Throws()
    {
        // Arrange
        var seed = await AddReleaseCollectionWithReleasesAsync("Main");
        var otherGroup = new ReleaseGroup
        {
            Name = "Other",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        var otherRelease = new Release
        {
            Name = "Other.Release",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/other",
            ReleaseGroup = otherGroup,
        };
        DbContext.Releases.Add(otherRelease);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() =>
            service.RemoveReleaseAsync(seed.CollectionId, otherRelease.Id)
        );
    }

    private async Task<Upload> AddUploadedReleaseAsync(
        ReleaseCollectionUploadSlotSeed seed,
        string archiveConfigName
    )
    {
        var slotUploadConfig = await DbContext
            .UploadConfigs.Where(uc => uc.CollectionUploadSlotId == seed.CollectionUploadSlotId)
            .OrderBy(uc => uc.Id)
            .FirstAsync();
        var release = new Release
        {
            Name = "Episode 3",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/e03",
            ReleaseGroupId = seed.ReleaseGroupId,
        };
        var upload = new Upload
        {
            UploadConfig = new UploadConfig
            {
                UploadSource = UploadSource.ArchiveFiles,
                Release = release,
                ArchiveConfig = new ArchiveConfig
                {
                    Release = release,
                    Name = archiveConfigName,
                    ArchiveFilesBasePath = "/tmp/archive",
                    ArchiverName = "rar",
                    ArchiveFileSizeMb = 512,
                },
                HosterRegistrationId = slotUploadConfig.HosterRegistrationId,
                Name = "Existing upload",
                LinkCrypters =
                [
                    new UploadConfigLinkCrypter
                    {
                        LinkCrypterRegistrationId = seed.LinkCrypterRegistrationId,
                        ContainerScope = LinkCrypterContainerScope.Release,
                        Password = "release-password",
                        LinkCrypterContainers = [],
                    },
                ],
            },
            UploadState = UploadState.Completed,
            OnlineState = OnlineState.Online,
            CreatedAt = DateTime.UtcNow,
            UploadedAt = DateTime.UtcNow,
            UploadedFiles =
            [
                new UploadedFile
                {
                    VideoFileRelativePath = "e03.rar",
                    HosterFileLink = "https://hoster.example/e03.rar",
                    OnlineState = OnlineState.Online,
                    CreatedAt = DateTime.UtcNow,
                },
            ],
        };
        DbContext.Uploads.Add(upload);
        await DbContext.SaveChangesAsync();

        return upload;
    }

    private async Task<ReleaseCollectionUploadSlotSeed> AddReleaseCollectionWithUploadSlotAsync(
        string? linkCrypterPassword = null,
        bool enableCaptcha = true,
        bool enableContainerDownload = true,
        bool enableClickAndLoad = true
    )
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = "Series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = "hostage.s01.german.ac3.dl.1080p.web.x265.fun.mkv",
            Name = "Hostage.S01.German.AC3.DL.1080p.Web.x265-FuN.mkv",
            CreatedAt = DateTime.UtcNow,
        };
        var collectionUploadSlot = new CollectionUploadSlot
        {
            ReleaseCollection = releaseCollection,
            Key = "rapidgator",
            Name = "Rapidgator",
            PasswordPolicy = CollectionUploadSlotPasswordPolicy.Ignore,
        };
        var linkCrypterRegistration = new LinkCrypterRegistration
        {
            Name = "ShareCrypt",
            LinkCrypterClassName = "ShareCryptLinkCrypter",
            SerializedConfig = "{}",
            IsActive = true,
        };

        DbContext.LinkCrypterRegistrations.Add(linkCrypterRegistration);
        DbContext.UploadConfigs.AddRange(
            CreateUploadConfig(
                releaseGroup,
                releaseCollection,
                collectionUploadSlot,
                "Episode 1",
                linkCrypterRegistration,
                linkCrypterPassword,
                enableCaptcha,
                enableContainerDownload,
                enableClickAndLoad
            ),
            CreateUploadConfig(
                releaseGroup,
                releaseCollection,
                collectionUploadSlot,
                "Episode 2",
                linkCrypterRegistration,
                linkCrypterPassword,
                enableCaptcha,
                enableContainerDownload,
                enableClickAndLoad
            )
        );
        await DbContext.SaveChangesAsync();

        return new ReleaseCollectionUploadSlotSeed(
            releaseGroup.Id,
            releaseCollection.Id,
            collectionUploadSlot.Id,
            linkCrypterRegistration.Id
        );
    }

    private static UploadConfig CreateUploadConfig(
        ReleaseGroup releaseGroup,
        ReleaseCollection releaseCollection,
        CollectionUploadSlot collectionUploadSlot,
        string releaseName,
        LinkCrypterRegistration linkCrypterRegistration,
        string? linkCrypterPassword,
        bool enableCaptcha,
        bool enableContainerDownload,
        bool enableClickAndLoad
    )
    {
        var release = new Release
        {
            Name = releaseName,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = $"/tmp/{releaseName}",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = releaseCollection,
        };
        var archiveConfig = new ArchiveConfig
        {
            Release = release,
            Name = $"{releaseName} archive",
            ArchiveFilesBasePath = "/tmp/archive",
            ArchiverName = "rar",
            ArchiveNamePrefix = releaseName,
            ArchiveFileSizeMb = 512,
        };
        var hosterRegistration = new HosterRegistration
        {
            Name = $"{releaseName} hoster",
            SerializedConfig = "{}",
            HosterClassName = "RapidgatorHoster",
            IsActive = true,
        };

        return new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            ArchiveConfig = archiveConfig,
            HosterRegistration = hosterRegistration,
            CollectionUploadSlot = collectionUploadSlot,
            Name = $"{releaseName} upload",
            LinkCrypters = linkCrypterPassword is null
                ? []
                :
                [
                    new UploadConfigLinkCrypter
                    {
                        LinkCrypterRegistration = linkCrypterRegistration,
                        ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
                        Password = linkCrypterPassword,
                        EnableCaptcha = enableCaptcha,
                        EnableContainerDownload = enableContainerDownload,
                        EnableClickAndLoad = enableClickAndLoad,
                        LinkCrypterContainers = [],
                    },
                ],
        };
    }

    private static TimeProvider CreateTimeProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["LocalTimezone"] = "UTC" })
            .Build();

        return new TimeProvider(configuration);
    }

    private async Task<ReleaseCollectionWithReleasesSeed> AddReleaseCollectionWithReleasesAsync(
        string archiveConfigName
    )
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = "Series",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = "hostage.s01",
            Name = "Hostage S01",
            CreatedAt = DateTime.UtcNow,
        };
        var release1 = new Release
        {
            Name = "Hostage.S01E01",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/e01",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = releaseCollection,
        };
        var release2 = new Release
        {
            Name = "Hostage.S01E02",
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = "/tmp/e02",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = releaseCollection,
        };
        DbContext.ArchiveConfigs.AddRange(
            new ArchiveConfig
            {
                Release = release1,
                Name = archiveConfigName,
                ArchiveFilesBasePath = "/tmp/archive",
                ArchiverName = "rar",
                ArchiveNamePrefix = "e01",
                ArchiveFileSizeMb = 512,
            },
            new ArchiveConfig
            {
                Release = release2,
                Name = archiveConfigName,
                ArchiveFilesBasePath = "/tmp/archive",
                ArchiverName = "rar",
                ArchiveNamePrefix = "e02",
                ArchiveFileSizeMb = 512,
            }
        );
        await DbContext.SaveChangesAsync();

        return new ReleaseCollectionWithReleasesSeed(
            releaseCollection.Id,
            [release1.Id, release2.Id]
        );
    }

    private sealed record ReleaseCollectionWithReleasesSeed(
        int CollectionId,
        IReadOnlyList<int> ReleaseIds
    );

    private sealed record ReleaseCollectionUploadSlotSeed(
        int ReleaseGroupId,
        int ReleaseCollectionId,
        int CollectionUploadSlotId,
        int LinkCrypterRegistrationId
    );
}
