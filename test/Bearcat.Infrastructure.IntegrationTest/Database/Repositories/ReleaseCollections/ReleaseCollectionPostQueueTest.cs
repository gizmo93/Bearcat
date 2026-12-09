using Bearcat.Abstractions.MediaMetadataDatabase;
using Bearcat.Domain.Entities;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Moq;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories.ReleaseCollections;

public class ReleaseCollectionPostQueueTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private ReleaseCollectionRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        repository = new ReleaseCollectionRepository(
            DbContext,
            DbContext,
            Mock.Of<IMediaMetadataDatabaseFactory>()
        );
    }

    [Test]
    public async Task GetPostQueueAsync_GroupsBySlot_AndExcludesPostedAndStandaloneOnlyCollections()
    {
        // Arrange
        var openCollection = await AddCollectionAsync(
            "Open.Collection",
            slotName: "1080p",
            linkCount: 2,
            useSlot: true,
            withCollectionContainer: true
        );

        await AddCollectionAsync(
            "Posted.Collection",
            slotName: "1080p",
            linkCount: 1,
            useSlot: true,
            uploadsPostedAt: DateTime.UtcNow.AddDays(1)
        );

        await AddCollectionAsync(
            "Standalone.Only.Collection",
            slotName: "1080p",
            linkCount: 1,
            useSlot: false
        );

        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);

        var item = result.ShouldHaveSingleItem();
        item.ReleaseCollectionId.ShouldBe(openCollection.Id);

        var slotGroup = item.SlotGroups.ShouldHaveSingleItem();
        slotGroup.SlotName.ShouldBe("1080p");

        var hoster = slotGroup.Hosters.ShouldHaveSingleItem();
        hoster.HosterAccountOrPoolName.ShouldBe("Open.Collection hoster");
        hoster.LinkCount.ShouldBe(2);

        var container = slotGroup.Containers.ShouldHaveSingleItem();
        container.LinkCrypterRegistrationName.ShouldBe("Open.Collection crypter");
        container.Count.ShouldBe(1);
    }

    [Test]
    public async Task GetPostQueueAsync_MoreQueuedCollectionsThanSqliteVariablesPerStatement_ReturnsAllQueuedCollections()
    {
        // Arrange
        const int queuedCollectionCount = 1050;

        foreach (var collectionNumber in Enumerable.Range(1, queuedCollectionCount))
        {
            AddCollectionEntities(
                $"Queued.Collection.{collectionNumber:0000}",
                slotName: "1080p",
                linkCount: 1,
                useSlot: true,
                withCollectionContainer: true
            );
        }

        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        await UpdatePostgresPlannerStatisticsAsync(DbContext);
        await LimitSqliteVariableCountPerStatementAsync(DbContext, maximumVariableCount: 1020);

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        result.Count.ShouldBe(queuedCollectionCount);
        result.ShouldAllBe(item =>
            item.SlotGroups.Count == 1
            && item.SlotGroups[0].Hosters.Count == 1
            && item.SlotGroups[0].Containers.Count == 1
        );
    }

    [Test]
    public async Task GetPostQueueAsync_SlotConfigWithLatestPendingUpload_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "Pending.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec([
                        new CollectionUploadSpec(
                            UploadState.Pending,
                            5,
                            HasUploadedAt: false,
                            FileCount: 0
                        ),
                    ]),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_SlotConfigWithoutUploads_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "Missing.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec([]),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_SecondReleaseInCollectionIncomplete_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "MultiRelease.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                ]),
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([
                        new CollectionUploadSpec(
                            UploadState.Pending,
                            5,
                            HasUploadedAt: false,
                            FileCount: 0
                        ),
                    ]),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_LatestSlotUploadCompletedAfterCanceledReupload_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "Reupload.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([
                        new CollectionUploadSpec(
                            UploadState.Canceled,
                            60,
                            HasUploadedAt: false,
                            FileCount: 0
                        ),
                        new CollectionUploadSpec(UploadState.Completed, 5),
                    ]),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_InactiveHosterSlotConfigWithoutUploads_IsIgnored_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "InactiveSlot.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec([], HosterActive: false),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_HosterAccountPoolSlotConfigWithoutActiveMember_IsIgnored_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "InactivePool.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec(
                        [
                            new CollectionUploadSpec(
                                UploadState.Pending,
                                5,
                                HasUploadedAt: false,
                                FileCount: 0
                            ),
                        ],
                        HosterActive: false,
                        UseHosterAccountPool: true
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_HosterAccountPoolSlotConfigWithActiveMemberAndUnassignedPendingUpload_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "PendingPool.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec(
                        [
                            new CollectionUploadSpec(
                                UploadState.Pending,
                                5,
                                HasUploadedAt: false,
                                FileCount: 0
                            ),
                        ],
                        UseHosterAccountPool: true
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_HosterAccountPoolSlotConfigWithCompletedUpload_ShowsHosterRegistrationOfUpload()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "CompletedPool.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [new CollectionUploadSpec(UploadState.Completed, 10)],
                        UseHosterAccountPool: true
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);

        // Assert
        var hoster = result
            .ShouldHaveSingleItem()
            .SlotGroups.ShouldHaveSingleItem()
            .Hosters.ShouldHaveSingleItem();
        hoster.HosterAccountOrPoolName.ShouldBe("CompletedPool.Collection hoster 1-1");
    }

    [Test]
    public async Task GetPostQueueAsync_StandaloneConfigIncomplete_DoesNotHideCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "StandaloneNoise.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                    new CollectionConfigSpec(
                        [
                            new CollectionUploadSpec(
                                UploadState.Pending,
                                5,
                                HasUploadedAt: false,
                                FileCount: 0
                            ),
                        ],
                        UseSlot: false
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_SlotLinkCrypterWithoutContainer_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "MissingContainer.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [new CollectionUploadSpec(UploadState.Completed, 10)],
                        LinkCrypters: [new CollectionLinkCrypterSpec(HasContainer: false)]
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_SlotLinkCrypterWithContainer_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "WithContainer.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [new CollectionUploadSpec(UploadState.Completed, 10)],
                        LinkCrypters: [new CollectionLinkCrypterSpec(HasContainer: true)]
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_ReuploadWithSlotContainerOfPreviousUpload_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "ReuploadPreviousContainer.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [
                            new CollectionUploadSpec(UploadState.Completed, 60),
                            new CollectionUploadSpec(UploadState.Completed, 5),
                        ],
                        LinkCrypters:
                        [
                            new CollectionLinkCrypterSpec(
                                HasContainer: true,
                                ContainerHasLatestUpload: false
                            ),
                        ]
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_ReuploadWithSlotContainerOfLatestUpload_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "ReuploadLatestContainer.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [
                            new CollectionUploadSpec(UploadState.Completed, 60),
                            new CollectionUploadSpec(UploadState.Completed, 5),
                        ],
                        LinkCrypters: [new CollectionLinkCrypterSpec(HasContainer: true)]
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_InactiveSlotLinkCrypterWithoutContainer_IsIgnored_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "InactiveCrypter.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec(
                        [new CollectionUploadSpec(UploadState.Completed, 10)],
                        LinkCrypters:
                        [
                            new CollectionLinkCrypterSpec(
                                HasContainer: false,
                                RegistrationActive: false
                            ),
                        ]
                    ),
                ]),
            ]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    [Test]
    public async Task GetPostQueueAsync_CollectionImageConfigWithoutUpload_HidesCollection()
    {
        // Arrange
        await AddPostQueueCollectionAsync(
            "MissingImage.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                ]),
            ],
            imageConfigs: [new CollectionImageConfigSpec(HasUpload: false)]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        result.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPostQueueAsync_CollectionImageConfigWithUpload_ShowsCollection()
    {
        // Arrange
        var collection = await AddPostQueueCollectionAsync(
            "WithImage.Collection",
            [
                new CollectionReleaseSpec([
                    new CollectionConfigSpec([new CollectionUploadSpec(UploadState.Completed, 10)]),
                ]),
            ],
            imageConfigs: [new CollectionImageConfigSpec(HasUpload: true)]
        );
        DbContext.ChangeTracker.Clear();

        // Act
        var result = await repository.GetPostQueueAsync(CancellationToken.None);
        var count = await repository.CountPostQueueAsync(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        result.ShouldHaveSingleItem().ReleaseCollectionId.ShouldBe(collection.Id);
    }

    private async Task<ReleaseCollection> AddPostQueueCollectionAsync(
        string name,
        IReadOnlyList<CollectionReleaseSpec> releases,
        DateTime? uploadsPostedAt = null,
        IReadOnlyList<CollectionImageConfigSpec>? imageConfigs = null
    )
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = $"{name} group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
            Releases = [],
        };

        var collection = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = $"key-{Guid.NewGuid():N}",
            Name = name,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = DateTime.UtcNow,
            UploadsPostedAt = uploadsPostedAt,
        };

        DbContext.AddRange(releaseGroup, collection);

        var releaseIndex = 0;
        foreach (var releaseSpec in releases)
        {
            releaseIndex++;
            var release = new Release
            {
                Name = $"{name}.S01E{releaseIndex:00}-GRP",
                CreatedAt = DateTime.UtcNow,
                ReleaseType = ReleaseType.Managed,
                ReleaseFolderPath = $"/tmp/{name}/{releaseIndex}",
                ReleaseGroup = releaseGroup,
                ReleaseCollection = collection,
            };
            DbContext.Add(release);

            var configIndex = 0;
            foreach (var configSpec in releaseSpec.Configs)
            {
                configIndex++;
                var archiveConfig = new ArchiveConfig
                {
                    Release = release,
                    Name = $"{name} archive {releaseIndex}-{configIndex}",
                    ArchiveFilesBasePath = "/tmp/archives",
                    ArchiverName = "RarArchiver",
                    ArchiveFileSizeMb = 100,
                };
                var hosterRegistration = new HosterRegistration
                {
                    Name = $"{name} hoster {releaseIndex}-{configIndex}",
                    SerializedConfig = "{}",
                    HosterClassName = "Rapidgator",
                    IsActive = configSpec.HosterActive,
                };

                CollectionUploadSlot? uploadSlot = null;
                if (configSpec.UseSlot)
                {
                    uploadSlot = new CollectionUploadSlot
                    {
                        ReleaseCollection = collection,
                        Key = $"{configSpec.SlotName}-{Guid.NewGuid():N}".ToLowerInvariant(),
                        Name = configSpec.SlotName,
                        UploadConfigs = [],
                    };
                    DbContext.Add(uploadSlot);
                }

                var uploadConfig = new UploadConfig
                {
                    UploadSource = UploadSource.ArchiveFiles,
                    Release = release,
                    ArchiveConfig = archiveConfig,
                    CollectionUploadSlot = uploadSlot,
                    Name = $"{name} upload {releaseIndex}-{configIndex}",
                    LinkCrypters = [],
                };

                if (configSpec.UseHosterAccountPool)
                {
                    uploadConfig.HosterAccountPool = new HosterAccountPool
                    {
                        Name = $"{name} pool {releaseIndex}-{configIndex}",
                        HosterClassName = hosterRegistration.HosterClassName,
                        Members =
                        [
                            new HosterAccountPoolMember
                            {
                                HosterRegistration = hosterRegistration,
                                Priority = 1,
                            },
                        ],
                    };
                }
                else
                {
                    uploadConfig.HosterRegistration = hosterRegistration;
                }
                DbContext.AddRange(archiveConfig, hosterRegistration, uploadConfig);

                var uploads = configSpec
                    .Uploads.Select(uploadSpec =>
                        AddCollectionUpload(name, uploadConfig, uploadSpec)
                    )
                    .ToList();

                var linkCrypterIndex = 0;
                foreach (var linkCrypterSpec in configSpec.LinkCrypters)
                {
                    linkCrypterIndex++;
                    AddCollectionLinkCrypter(
                        name: $"{name} {releaseIndex}-{configIndex}-{linkCrypterIndex}",
                        uploadConfig: uploadConfig,
                        uploadSlot: uploadSlot,
                        uploads: uploads,
                        spec: linkCrypterSpec
                    );
                }
            }
        }

        var imageConfigIndex = 0;
        foreach (var imageConfigSpec in imageConfigs ?? [])
        {
            imageConfigIndex++;
            AddCollectionImageUploadConfig(
                collection,
                $"{name} image {imageConfigIndex}",
                imageConfigSpec
            );
        }

        await DbContext.SaveChangesAsync();

        return collection;
    }

    private void AddCollectionLinkCrypter(
        string name,
        UploadConfig uploadConfig,
        CollectionUploadSlot? uploadSlot,
        IReadOnlyList<Upload> uploads,
        CollectionLinkCrypterSpec spec
    )
    {
        var linkCrypterRegistration = new LinkCrypterRegistration
        {
            Name = $"{name} crypter",
            LinkCrypterClassName = "FileCrypt",
            SerializedConfig = "{}",
            IsActive = spec.RegistrationActive,
        };
        var uploadConfigLinkCrypter = new UploadConfigLinkCrypter
        {
            UploadConfig = uploadConfig,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
            LinkCrypterContainers = [],
        };
        DbContext.AddRange(linkCrypterRegistration, uploadConfigLinkCrypter);

        if (!spec.HasContainer || uploadSlot is null)
        {
            return;
        }

        var uploadsByRecency = uploads
            .OrderByDescending(upload => upload.UploadedAt ?? upload.CreatedAt)
            .ToList();
        var containerUpload = spec.ContainerHasLatestUpload
            ? uploadsByRecency.First()
            : uploadsByRecency.Last();

        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.ReleaseCollection,
            CollectionUploadSlot = uploadSlot,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerUrl = $"https://filecrypt.example/{name}",
            State = LinkCrypterContainerState.Created,
            CreatedAt = DateTime.UtcNow,
        };
        container.SourceUploads.Add(
            new LinkCrypterContainerSourceUpload
            {
                LinkCrypterContainer = container,
                Upload = containerUpload,
            }
        );
        DbContext.Add(container);
    }

    private void AddCollectionImageUploadConfig(
        ReleaseCollection collection,
        string name,
        CollectionImageConfigSpec spec
    )
    {
        var imageHosterRegistration = new ImageHosterRegistration
        {
            Name = $"{name} hoster",
            ImageHosterClassName = "PiXhost",
            SerializedConfig = "{}",
            IsActive = spec.HosterActive,
        };
        var imageUploadConfig = new ImageUploadConfig
        {
            ReleaseCollection = collection,
            ImageHosterRegistration = imageHosterRegistration,
            Name = name,
            ImageUploads = [],
        };
        DbContext.AddRange(imageHosterRegistration, imageUploadConfig);

        if (spec.HasUpload)
        {
            DbContext.Add(
                new ImageUpload
                {
                    ImageUploadConfig = imageUploadConfig,
                    CreatedAt = DateTime.UtcNow,
                    UploadedAt = DateTime.UtcNow,
                    UploadState = UploadState.Completed,
                }
            );
        }
    }

    private Upload AddCollectionUpload(
        string name,
        UploadConfig uploadConfig,
        CollectionUploadSpec spec
    )
    {
        var createdAt = DateTime.UtcNow.AddMinutes(-spec.CreatedMinutesAgo);
        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = uploadConfig.HosterRegistration
                ?? (
                    spec.FileCount > 0
                        ? uploadConfig.HosterAccountPool!.Members[0].HosterRegistration
                        : null
                ),
            CreatedAt = createdAt,
            UploadedAt = spec.HasUploadedAt ? createdAt : null,
            UploadState = spec.State,
            OnlineState = OnlineState.Online,
            UploadedFiles = [],
        };

        if (spec.FileCount > 0)
        {
            var archive = new Archive
            {
                ArchiveConfig = uploadConfig.ArchiveConfig!,
                ArchiveFolderPath = "/tmp/archives",
                CreatedAt = createdAt,
                ArchiveState = ArchiveState.Created,
                ArchiveFileSizeMb = 100,
            };
            upload.Archive = archive;
            DbContext.Add(archive);

            for (var i = 0; i < spec.FileCount; i++)
            {
                var archiveFile = new ArchiveFile
                {
                    Archive = archive,
                    FullFileName = $"{name}.{uploadConfig.Name}.part{i:00}-{Guid.NewGuid():N}.rar",
                    UploadedFiles = [],
                };
                upload.UploadedFiles.Add(
                    new UploadedFile
                    {
                        Upload = upload,
                        ArchiveFile = archiveFile,
                        HosterFileLink = $"https://hoster.example/{name}/{Guid.NewGuid():N}",
                        OnlineState = OnlineState.Online,
                        CreatedAt = createdAt,
                    }
                );
                DbContext.Add(archiveFile);
            }
        }

        DbContext.Add(upload);

        return upload;
    }

    private sealed record CollectionUploadSpec(
        UploadState State,
        int CreatedMinutesAgo,
        bool HasUploadedAt = true,
        int FileCount = 1
    );

    private sealed record CollectionConfigSpec(
        IReadOnlyList<CollectionUploadSpec> Uploads,
        bool UseSlot = true,
        bool HosterActive = true,
        string SlotName = "1080p",
        bool UseHosterAccountPool = false,
        IReadOnlyList<CollectionLinkCrypterSpec> LinkCrypters = null!
    )
    {
        public IReadOnlyList<CollectionLinkCrypterSpec> LinkCrypters { get; } = LinkCrypters ?? [];
    }

    private sealed record CollectionLinkCrypterSpec(
        bool HasContainer,
        bool RegistrationActive = true,
        bool ContainerHasLatestUpload = true
    );

    private sealed record CollectionImageConfigSpec(bool HasUpload, bool HosterActive = true);

    private sealed record CollectionReleaseSpec(IReadOnlyList<CollectionConfigSpec> Configs);

    private async Task<ReleaseCollection> AddCollectionAsync(
        string name,
        string slotName,
        int linkCount,
        bool useSlot,
        bool withCollectionContainer = false,
        DateTime? uploadsPostedAt = null
    )
    {
        var collection = AddCollectionEntities(
            name,
            slotName,
            linkCount,
            useSlot,
            withCollectionContainer,
            uploadsPostedAt
        );

        await DbContext.SaveChangesAsync();

        return collection;
    }

    private ReleaseCollection AddCollectionEntities(
        string name,
        string slotName,
        int linkCount,
        bool useSlot,
        bool withCollectionContainer = false,
        DateTime? uploadsPostedAt = null
    )
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = $"{name} group",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
            Releases = [],
        };

        var collection = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Key = $"key-{Guid.NewGuid():N}",
            Name = name,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = DateTime.UtcNow,
            UploadsPostedAt = uploadsPostedAt,
        };

        var release = new Release
        {
            Name = $"{name}.S01E01-GRP",
            CreatedAt = DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroup = releaseGroup,
            ReleaseCollection = collection,
        };

        var archiveConfig = new ArchiveConfig
        {
            Release = release,
            Name = $"{name} archive",
            ArchiveFilesBasePath = "/tmp/archives",
            ArchiverName = "RarArchiver",
            ArchiveFileSizeMb = 100,
        };

        var hosterRegistration = new HosterRegistration
        {
            Name = $"{name} hoster",
            SerializedConfig = "{}",
            HosterClassName = "Rapidgator",
            IsActive = true,
        };

        CollectionUploadSlot? uploadSlot = null;
        if (useSlot)
        {
            uploadSlot = new CollectionUploadSlot
            {
                ReleaseCollection = collection,
                Key = slotName.ToLowerInvariant(),
                Name = slotName,
                UploadConfigs = [],
            };
        }

        var uploadConfig = new UploadConfig
        {
            UploadSource = UploadSource.ArchiveFiles,
            Release = release,
            HosterRegistration = hosterRegistration,
            ArchiveConfig = archiveConfig,
            CollectionUploadSlot = uploadSlot,
            Name = $"{name} upload",
            LinkCrypters = [],
        };

        var archive = new Archive
        {
            ArchiveConfig = archiveConfig,
            ArchiveFolderPath = "/tmp/archives",
            CreatedAt = DateTime.UtcNow,
            ArchiveState = ArchiveState.Created,
            ArchiveFileSizeMb = 100,
        };

        var upload = new Upload
        {
            UploadConfig = uploadConfig,
            HosterRegistration = uploadConfig.HosterRegistration,
            Archive = archive,
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            UploadedAt = DateTime.UtcNow,
            UploadState = UploadState.Completed,
            OnlineState = OnlineState.Online,
            UploadedFiles = [],
        };

        for (var i = 0; i < linkCount; i++)
        {
            var archiveFile = new ArchiveFile
            {
                Archive = archive,
                FullFileName = $"{name}.part{i:00}.rar",
                UploadedFiles = [],
            };
            upload.UploadedFiles.Add(
                new UploadedFile
                {
                    Upload = upload,
                    ArchiveFile = archiveFile,
                    HosterFileLink = $"https://hoster.example/{name}/{i}",
                    OnlineState = OnlineState.Online,
                    CreatedAt = DateTime.UtcNow,
                }
            );
        }

        DbContext.AddRange(releaseGroup, collection, release, archiveConfig, hosterRegistration);
        if (uploadSlot is not null)
        {
            DbContext.Add(uploadSlot);
        }

        DbContext.AddRange(uploadConfig, archive, upload);

        if (withCollectionContainer && uploadSlot is not null)
        {
            var linkCrypterRegistration = new LinkCrypterRegistration
            {
                Name = $"{name} crypter",
                LinkCrypterClassName = "FileCrypt",
                SerializedConfig = "{}",
                IsActive = true,
            };

            var container = new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.ReleaseCollection,
                CollectionUploadSlot = uploadSlot,
                LinkCrypterRegistration = linkCrypterRegistration,
                ContainerUrl = $"https://filecrypt.example/{name}",
                State = LinkCrypterContainerState.Created,
                CreatedAt = DateTime.UtcNow,
            };

            DbContext.AddRange(linkCrypterRegistration, container);
        }

        return collection;
    }
}
