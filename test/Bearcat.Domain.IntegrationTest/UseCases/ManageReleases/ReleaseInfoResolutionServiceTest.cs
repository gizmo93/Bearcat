using Bearcat.Abstractions.Archiver;
using Bearcat.Abstractions.Hoster;
using Bearcat.Abstractions.ImageHoster.Results;
using Bearcat.Abstractions.LinkCrypter;
using Bearcat.Abstractions.MediaMetadataDatabase;
using Bearcat.Abstractions.NfoDatabase;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared.MediaMetadataResolution;
using Bearcat.Domain.UseCases.ManageDistributionSites.Repositories;
using Bearcat.Domain.UseCases.ManageForumPostTemplates.Rendering;
using Bearcat.Domain.UseCases.ManageReleases;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;
using Bearcat.Domain.UseCases.ManageReleases.NfoGeneration;
using Bearcat.Domain.UseCases.ManageReleases.ReleaseInfoResolution;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.Infrastructure.Security;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Shouldly;
using DomainReleaseNfo = Bearcat.Domain.Entities.ReleaseNfo;
using NfoReleaseInfo = Bearcat.Abstractions.NfoDatabase.ReleaseInfo;
using ReleaseNfo = Bearcat.Abstractions.NfoDatabase.ReleaseNfo;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.IntegrationTest.UseCases.ManageReleases;

public class ReleaseInfoResolutionServiceTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private const string WorkingDatabaseClassName = "WorkingNfoDatabase";
    private const string NfoProviderDatabaseClassName = "NfoProviderDatabase";
    private const string OtherWorkerNfoDatabaseClassName = "OtherWorkerNfoDatabase";
    private const string SerializedConfig = "{\"apiKey\":\"secret\"}";
    private const string TmdbMediaDatabaseClassName = "TmdbMediaDatabase";

    private const string DieFliegeMediaInfoJson = """
        {
            "media": {
                "track": [
                    { "@type": "General", "Format": "Matroska", "Duration": "6275.102" },
                    {
                        "@type": "Video",
                        "StreamOrder": "0",
                        "Format": "AVC",
                        "Width": "1920",
                        "Height": "1040",
                        "BitRate": "16450000",
                        "Duration": "6275.102000000",
                        "Language": "en",
                        "Default": "Yes",
                        "Encoded_Library_Settings": "cabac=1 / ref=4 / me=umh / rc_lookahead=60 / rc=2pass / mbtree=1 / bitrate=16450 / ratetol=1.0"
                    },
                    {
                        "@type": "Audio",
                        "StreamOrder": "1",
                        "Format": "AC-3",
                        "Format_Commercial_IfAny": "Dolby Digital",
                        "Title": "German [ DVD Audio ]",
                        "Language": "de",
                        "Channels": "6",
                        "BitRate": "384000",
                        "Default": "Yes"
                    },
                    {
                        "@type": "Audio",
                        "StreamOrder": "2",
                        "Format": "AC-3",
                        "Format_Commercial_IfAny": "Dolby Digital",
                        "Language": "en",
                        "Channels": "6",
                        "BitRate": "640000",
                        "Default": "Yes"
                    },
                    {
                        "@type": "Text",
                        "StreamOrder": "3",
                        "Format": "UTF-8",
                        "CodecID": "S_TEXT/UTF8",
                        "Title": "German Forced",
                        "Language": "de",
                        "Forced": "No"
                    },
                    {
                        "@type": "Text",
                        "StreamOrder": "4",
                        "Format": "UTF-8",
                        "CodecID": "S_TEXT/UTF8",
                        "Language": "de",
                        "Forced": "No"
                    },
                    {
                        "@type": "Text",
                        "StreamOrder": "5",
                        "Format": "UTF-8",
                        "CodecID": "S_TEXT/UTF8",
                        "Language": "en",
                        "Forced": "No"
                    }
                ]
            }
        }
        """;

    private Mock<INfoDatabaseFactory> nfoDatabaseFactoryMock = null!;
    private Dictionary<string, INfoDatabase> nfoDatabasesByClassName = null!;
    private Mock<IMediaMetadataDatabaseFactory> metadataDatabaseFactoryMock = null!;
    private ReleaseInfoResolutionService service = null!;
    private readonly List<string> tempReleaseFolders = [];

    [SetUp]
    public void Setup()
    {
        nfoDatabaseFactoryMock = new Mock<INfoDatabaseFactory>(MockBehavior.Strict);
        nfoDatabasesByClassName = [];
        nfoDatabaseFactoryMock
            .Setup(factory => factory.GetByClassName())
            .Returns(nfoDatabasesByClassName);
        metadataDatabaseFactoryMock = new Mock<IMediaMetadataDatabaseFactory>(MockBehavior.Strict);

        var releaseInfoRepository = new ReleaseInfoRepository(
            DbContext,
            DbContext,
            NoOpSecretProtector.Instance
        );

        service = new ReleaseInfoResolutionService(
            releaseInfoRepository,
            nfoDatabaseFactoryMock.Object,
            new ReleaseNfoResolver(
                nfoDatabaseFactoryMock.Object,
                new Mock<ILogger<ReleaseNfoResolver>>().Object
            ),
            new ReleaseInfoResolver(
                releaseInfoRepository,
                nfoDatabaseFactoryMock.Object,
                new Mock<ILogger<ReleaseInfoResolver>>().Object
            ),
            new ReleaseMetadataResolver(
                new MediaMetadataResolver(
                    new MediaMetadataResolverRepository(DbContext, NoOpSecretProtector.Instance),
                    metadataDatabaseFactoryMock.Object,
                    new Mock<ILogger<MediaMetadataResolver>>().Object
                ),
                nfoDatabaseFactoryMock.Object,
                new Mock<ILogger<ReleaseMetadataResolver>>().Object
            ),
            new ReleaseClassificationService(
                new ReleaseClassificationRepository(DbContext),
                CreateTimeProvider(),
                new Mock<ILogger<ReleaseClassificationService>>().Object
            ),
            new Mock<ILogger<ReleaseInfoResolutionService>>().Object,
            CreateTimeProvider()
        );
    }

    [TearDown]
    public void DeleteTempReleaseFolders()
    {
        foreach (var tempReleaseFolder in tempReleaseFolders)
        {
            if (Directory.Exists(tempReleaseFolder))
            {
                Directory.Delete(tempReleaseFolder, recursive: true);
            }
        }

        tempReleaseFolders.Clear();
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_ActiveDatabaseReturnsInfo_PersistsReleaseInfo()
    {
        // Arrange
        var release = await AddReleaseAsync("Bearcat.Release.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);

        var nfoDatabaseMock = SetupNfoDatabase(
            WorkingDatabaseClassName,
            "Bearcat.Release.2026-GRP",
            CreateReleaseInfo("Bearcat.Release.2026-GRP")
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        DbContext.ChangeTracker.Clear();
        var persistedInfo = await DbContext
            .ReleaseInfos.Include(info => info.ExternalInfos)
            .SingleAsync();

        persistedInfo.ReleaseId.ShouldBe(release.Id);
        persistedInfo.NfoDatabaseClassName.ShouldBe(WorkingDatabaseClassName);
        persistedInfo.ReleaseName.ShouldBe("Bearcat.Release.2026-GRP");
        persistedInfo.ReleaseDatabaseUrl.ShouldBe("https://www.xrel.to/release/123");
        persistedInfo.SizeNumber.ShouldBe(12);
        persistedInfo.SizeUnit.ShouldBe("GB");
        persistedInfo.VideoType.ShouldBe("WEB");
        persistedInfo.AudioType.ShouldBe("AC3");

        var metadata = await DbContext.ReleaseMetadata.SingleAsync();
        metadata.ReleaseId.ShouldBe(release.Id);
        metadata.MetadataDatabaseClassName.ShouldBe(WorkingDatabaseClassName);
        metadata.Title.ShouldBe("Bearcat Movie");
        metadata.Genre.ShouldBe("Drama, Sci-Fi");
        metadata.Description.ShouldBe("Bearcat plot");
        metadata.CoverUrl.ShouldBe("https://uploads2.xrel.to/img_cover/movie123.JPG");

        var externalInfo = persistedInfo.ExternalInfos.Single();
        externalInfo.Type.ShouldBe(ExternalInfoType.Movie);
        externalInfo.Title.ShouldBe("Bearcat Movie");
        externalInfo.Urls.ShouldContain(url =>
            url.Type == UrlType.Imdb && url.Url == "https://www.imdb.com/de/title/tt1234567"
        );
        externalInfo.Urls.ShouldContain(url =>
            url.Type == UrlType.Other && url.Url == "https://www.xrel.to/movie/123"
        );

        nfoDatabaseMock.Verify(
            database =>
                database.GetReleaseInfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    "Bearcat.Release.2026-GRP",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_LocalNfoFileExists_PersistsReleaseNfo()
    {
        // Arrange
        var releaseFolderPath = CreateTempReleaseFolder();
        await File.WriteAllTextAsync(
            Path.Combine(releaseFolderPath, "bearcat.nfo"),
            "local nfo content"
        );
        var release = await AddReleaseAsync("Bearcat.Local.Nfo.2026-GRP", releaseFolderPath);
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);

        SetupNfoDatabase(
            WorkingDatabaseClassName,
            "Bearcat.Local.Nfo.2026-GRP",
            CreateReleaseInfo("Bearcat.Local.Nfo.2026-GRP")
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.ReleaseNfo)
            .SingleAsync();
        var persistedInfo = persistedRelease.ReleaseInfo!;

        persistedInfo.ReleaseId.ShouldBe(release.Id);
        persistedRelease.ReleaseNfo.ShouldNotBeNull();
        persistedRelease.ReleaseNfo.FileName.ShouldBe("bearcat.nfo");
        persistedRelease.ReleaseNfo.Content.ShouldBe("local nfo content");

        var nfoFiles = Directory.GetFiles(releaseFolderPath, "*.nfo");
        nfoFiles.Length.ShouldBe(1);
        Path.GetFileName(nfoFiles[0]).ShouldBe("bearcat.nfo");
        (await File.ReadAllTextAsync(nfoFiles[0])).ShouldBe("local nfo content");
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_NoLocalNfo_UsesProviderAfterReleaseInfoDatabase()
    {
        // Arrange
        const string xrelDatabaseClassName = "XrelNfoDatabase";
        var release = await AddReleaseAsync("Bearcat.Remote.Nfo.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(xrelDatabaseClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(NfoProviderDatabaseClassName, isActive: true);

        SetupNfoDatabase(
            xrelDatabaseClassName,
            "Bearcat.Remote.Nfo.2026-GRP",
            CreateReleaseInfo("Bearcat.Remote.Nfo.2026-GRP")
        );
        var providerMock = SetupNfoProvider(
            NfoProviderDatabaseClassName,
            "Bearcat.Remote.Nfo.2026-GRP",
            new ReleaseNfo("remote.nfo", "remote nfo content")
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.ReleaseNfo)
            .SingleAsync();
        var persistedInfo = persistedRelease.ReleaseInfo!;

        persistedInfo.ReleaseId.ShouldBe(release.Id);
        persistedInfo.NfoDatabaseClassName.ShouldBe(xrelDatabaseClassName);
        persistedRelease.ReleaseNfo.ShouldNotBeNull();
        persistedRelease.ReleaseNfo.FileName.ShouldBe("remote.nfo");
        persistedRelease.ReleaseNfo.Content.ShouldBe("remote nfo content");

        providerMock.Verify(
            provider =>
                provider.GetReleaseNfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    "Bearcat.Remote.Nfo.2026-GRP",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_MultipleNfoProviders_UsesLowestNfoResolutionPriorityFirst()
    {
        // Arrange
        const string xrelDatabaseClassName = "XrelNfoDatabase";
        const string lastNfoProviderClassName = "AlphaNfoProvider";
        const string firstNfoProviderClassName = "ZuluNfoProvider";
        await AddReleaseAsync("Bearcat.Nfo.Order.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(xrelDatabaseClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(lastNfoProviderClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(firstNfoProviderClassName, isActive: true);

        SetupNfoDatabase(
            xrelDatabaseClassName,
            "Bearcat.Nfo.Order.2026-GRP",
            CreateReleaseInfo("Bearcat.Nfo.Order.2026-GRP")
        );

        var lastNfoProviderMock = SetupNfoProvider(
            lastNfoProviderClassName,
            "Bearcat.Nfo.Order.2026-GRP",
            new ReleaseNfo("stripped.nfo", "stripped nfo content"),
            nfoResolutionPriority: 1000
        );

        SetupNfoProvider(
            firstNfoProviderClassName,
            "Bearcat.Nfo.Order.2026-GRP",
            new ReleaseNfo("original.nfo", "original nfo content"),
            nfoResolutionPriority: 100
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        DbContext.ChangeTracker.Clear();

        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseNfo)
            .SingleAsync();

        persistedRelease.ReleaseNfo.ShouldNotBeNull();
        persistedRelease.ReleaseNfo.FileName.ShouldBe("original.nfo");
        persistedRelease.ReleaseNfo.Content.ShouldBe("original nfo content");

        lastNfoProviderMock.Verify(
            provider =>
                provider.GetReleaseNfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_RemoteNfoAndReleaseFolderExists_WritesNfoFileToDisk()
    {
        // Arrange
        const string xrelDatabaseClassName = "XrelNfoDatabase";
        var releaseFolderPath = CreateTempReleaseFolder();
        var release = await AddReleaseAsync("Bearcat.Remote.Nfo.Save.2026-GRP", releaseFolderPath);
        await AddNfoDatabaseRegistrationAsync(xrelDatabaseClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(NfoProviderDatabaseClassName, isActive: true);

        SetupNfoDatabase(
            xrelDatabaseClassName,
            "Bearcat.Remote.Nfo.Save.2026-GRP",
            CreateReleaseInfo("Bearcat.Remote.Nfo.Save.2026-GRP")
        );
        SetupNfoProvider(
            NfoProviderDatabaseClassName,
            "Bearcat.Remote.Nfo.Save.2026-GRP",
            new ReleaseNfo("remote.nfo", "remote nfo content")
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        var nfoFilePath = Path.Combine(releaseFolderPath, "remote.nfo");
        File.Exists(nfoFilePath).ShouldBeTrue();
        (await File.ReadAllTextAsync(nfoFilePath)).ShouldBe("remote nfo content");

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.ReleaseNfo)
            .SingleAsync();
        var persistedInfo = persistedRelease.ReleaseInfo!;

        persistedInfo.ReleaseId.ShouldBe(release.Id);
        persistedRelease.ReleaseNfo.ShouldNotBeNull();
        persistedRelease.ReleaseNfo.FileName.ShouldBe("remote.nfo");
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_FirstDatabaseReturnsNull_UsesNextDatabase()
    {
        // Arrange
        const string emptyDatabaseClassName = "EmptyNfoDatabase";
        await AddReleaseAsync("Fallback.Release.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(emptyDatabaseClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);

        var emptyConfigMock = new Mock<INfoDatabaseConfig>(MockBehavior.Strict);
        var emptyDatabaseMock = new Mock<INfoDatabase>(MockBehavior.Strict);
        emptyDatabaseMock.SetupGet(database => database.ResolutionPriority).Returns(100);
        emptyDatabaseMock
            .Setup(database => database.DeserializeConfig(SerializedConfig))
            .Returns(emptyConfigMock.Object);
        emptyDatabaseMock
            .Setup(database =>
                database.GetReleaseInfoAsync(
                    emptyConfigMock.Object,
                    "Fallback.Release.2026-GRP",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((NfoReleaseInfo?)null);
        nfoDatabaseFactoryMock
            .Setup(factory => factory.Get(emptyDatabaseClassName))
            .Returns(emptyDatabaseMock.Object);
        nfoDatabasesByClassName[emptyDatabaseClassName] = emptyDatabaseMock.Object;

        SetupNfoDatabase(
            WorkingDatabaseClassName,
            "Fallback.Release.2026-GRP",
            CreateReleaseInfo("Fallback.Release.2026-GRP")
        );

        // Act
        var resolvedCount = await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        resolvedCount.ShouldBe(1);

        DbContext.ChangeTracker.Clear();
        var persistedInfo = await DbContext.ReleaseInfos.SingleAsync();

        persistedInfo.NfoDatabaseClassName.ShouldBe(WorkingDatabaseClassName);
        emptyDatabaseMock.Verify(
            database =>
                database.GetReleaseInfoAsync(
                    emptyConfigMock.Object,
                    "Fallback.Release.2026-GRP",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_FirstMatchHasNoImdb_UsesNextDatabaseForIdentifier()
    {
        const string xrelClassName = "XrelNfoDatabase";
        const string srrdbClassName = "SrrdbNfoDatabase";
        const string releaseName = "English.Release.2026-GRP";

        await AddReleaseAsync(releaseName);
        await AddNfoDatabaseRegistrationAsync(xrelClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(srrdbClassName, isActive: true);

        SetupNfoDatabase(
            xrelClassName,
            releaseName,
            CreateReleaseInfo(releaseName) with
            {
                ExternalInfos = [],
            }
        );
        SetupNfoDatabase(srrdbClassName, releaseName, CreateReleaseInfo(releaseName));

        await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        DbContext.ChangeTracker.Clear();
        var release = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.ExternalIdentifiers)
            .SingleAsync();

        release.ReleaseInfo!.NfoDatabaseClassName.ShouldBe(xrelClassName);
        var identifier = release.ExternalIdentifiers.ShouldHaveSingleItem();
        identifier.Value.ShouldBe("tt1234567");
        identifier.Source.ShouldBe(ExternalIdentifierSource.Srrdb);
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_MissingInfosAcrossBatches_MarksCheckedAndSkipsRecentlyChecked()
    {
        // Arrange
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);
        var recentlyCheckedAt = DateTime.UtcNow.AddHours(-1);
        var skippedRelease = await AddReleaseAsync(
            "Recently.Checked.Release.2026-GRP",
            releaseInfoCheckedAt: recentlyCheckedAt
        );
        var unresolvedReleases = new List<Release>();

        for (var i = 0; i < 50; i++)
        {
            unresolvedReleases.Add(await AddReleaseAsync($"Unresolved.Release.{i:00}.2026-GRP"));
        }

        var resolvedRelease = await AddReleaseAsync("Resolved.Release.2026-GRP");
        var releaseInfosByReleaseName = unresolvedReleases
            .Select(release => release.Name)
            .ToDictionary(name => name, _ => (NfoReleaseInfo?)null);
        releaseInfosByReleaseName[resolvedRelease.Name] = CreateReleaseInfo(resolvedRelease.Name);
        var nfoDatabaseMock = SetupNfoDatabase(releaseInfosByReleaseName);

        // Act
        await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);
        await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var releases = await DbContext
            .Releases.Include(release => release.ReleaseInfo)
            .ToDictionaryAsync(release => release.Name);

        foreach (var release in unresolvedReleases)
        {
            releases[release.Name].ReleaseInfo.ShouldBeNull();
            releases[release.Name].ReleaseInfoCheckedAt.ShouldNotBeNull();
            releases[release.Name]
                .ReleaseInfoCheckedAt.GetValueOrDefault()
                .ShouldBeGreaterThan(release.CreatedAt);
        }

        var persistedResolvedRelease = releases[resolvedRelease.Name];
        persistedResolvedRelease.ReleaseInfo.ShouldNotBeNull();
        persistedResolvedRelease.ReleaseInfo.ReleaseName.ShouldBe(resolvedRelease.Name);
        persistedResolvedRelease.ReleaseInfoCheckedAt.ShouldNotBeNull();
        persistedResolvedRelease
            .ReleaseInfoCheckedAt.GetValueOrDefault()
            .ShouldBeGreaterThan(resolvedRelease.CreatedAt);

        var persistedSkippedRelease = releases[skippedRelease.Name];
        persistedSkippedRelease.ReleaseInfo.ShouldBeNull();
        persistedSkippedRelease.ReleaseInfoCheckedAt.ShouldNotBeNull();
        persistedSkippedRelease.ReleaseInfoCheckedAt.Value.ShouldBe(
            recentlyCheckedAt,
            TimeSpan.FromSeconds(1)
        );

        foreach (var release in unresolvedReleases.Append(resolvedRelease))
        {
            nfoDatabaseMock.Verify(
                database =>
                    database.GetReleaseInfoAsync(
                        It.IsAny<INfoDatabaseConfig>(),
                        release.Name,
                        It.IsAny<CancellationToken>()
                    ),
                Times.Once
            );
        }

        nfoDatabaseMock.Verify(
            database =>
                database.GetReleaseInfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    skippedRelease.Name,
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Test]
    public async Task SaveNfoFileAsync_LocalNfoExists_DoesNotOverwrite()
    {
        // Arrange
        var releaseFolderPath = CreateTempReleaseFolder();
        var filePath = Path.Combine(releaseFolderPath, "existing.nfo");
        await File.WriteAllTextAsync(filePath, "existing content");

        // Act
        var result = await ReleaseNfoService.SaveNfoFileAsync(
            releaseFolderPath,
            "bearcat.nfo",
            "Bearcat.Release.2026-GRP",
            "new content",
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(ReleaseNfoFileSaveResult.AlreadyExists);
        (await File.ReadAllTextAsync(filePath)).ShouldBe("existing content");
        File.Exists(Path.Combine(releaseFolderPath, "bearcat.nfo")).ShouldBeFalse();
    }

    [Test]
    public async Task SaveNfoFileAsync_OverwriteWithDifferentName_ReplacesExistingNfo()
    {
        // Arrange
        var releaseFolderPath = CreateTempReleaseFolder();
        var existingPath = Path.Combine(releaseFolderPath, "existing.nfo");
        await File.WriteAllTextAsync(existingPath, "existing content");

        // Act
        var result = await ReleaseNfoService.SaveNfoFileAsync(
            releaseFolderPath,
            "bearcat.nfo",
            "Bearcat.Release.2026-GRP",
            "new content",
            overwrite: true,
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(ReleaseNfoFileSaveResult.Saved);
        File.Exists(existingPath).ShouldBeFalse();
        var filePath = Path.Combine(releaseFolderPath, "bearcat.nfo");
        (await File.ReadAllTextAsync(filePath)).ShouldBe("new content");
    }

    [Test]
    public async Task SaveNfoFileAsync_StoredFileNameMissing_UsesReleaseName()
    {
        // Arrange
        var releaseFolderPath = CreateTempReleaseFolder();

        // Act
        var result = await ReleaseNfoService.SaveNfoFileAsync(
            releaseFolderPath,
            string.Empty,
            "Bearcat.Release.2026-GRP",
            "nfo content",
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(ReleaseNfoFileSaveResult.Saved);
        var filePath = Path.Combine(releaseFolderPath, "Bearcat.Release.2026-GRP.nfo");
        File.Exists(filePath).ShouldBeTrue();
        (await File.ReadAllTextAsync(filePath)).ShouldBe("nfo content");
    }

    [Test]
    public async Task UpdateNfoAsync_ManualNfoReplacesGeneratedNfo_PersistsNfoAndImdbAndClearsGeneratedFlag()
    {
        var release = await AddReleaseAsync("Manual.Nfo.Release.2026-GRP");
        release.ReleaseNfo = new DomainReleaseNfo
        {
            FileName = "generated.nfo",
            Content = "generated nfo content",
            IsGenerated = true,
        };
        await DbContext.SaveChangesAsync();
        var infoService = CreateReleaseInfoService();

        await infoService.UpdateNfoAsync(
            release.Id,
            "manual.nfo",
            "https://www.imdb.com/title/tt7654321/",
            CancellationToken.None
        );

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.ReleaseNfo)
            .Include(item => item.ExternalIdentifiers)
            .SingleAsync();

        persistedRelease.ReleaseInfo.ShouldBeNull();
        persistedRelease.ReleaseNfo!.FileName.ShouldBe("manual.nfo");
        persistedRelease.ReleaseNfo.IsGenerated.ShouldBeFalse();
        persistedRelease.ExternalIdentifiers.ShouldHaveSingleItem().Value.ShouldBe("tt7654321");
    }

    [Test]
    public async Task GenerateNfoAsync_ReleaseWithMediaInfo_StoresRenderedDefaultTemplateAsGeneratedNfo()
    {
        // Arrange
        var release = await AddReleaseAsync(
            "Die.Fliege.II.Die.Geburt.einer.neuen.Generation.1989.German.AC3D.DL.1080p.BluRay.x264-toto"
        );
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = TmdbMediaDatabaseClassName,
            Title = "Die Fliege II: Die Geburt einer neuen Generation",
        };
        release.ExternalIdentifiers.Add(
            new ReleaseExternalIdentifier
            {
                Type = ExternalIdentifierType.Imdb,
                Value = "tt0097368",
                Source = ExternalIdentifierSource.Tmdb,
            }
        );
        release.MediaFiles.Add(
            new ReleaseMediaFile
            {
                RelativePath = "Die.Fliege.II.mkv",
                SizeBytes = 13_700_000_000,
                MediaInfoJson = DieFliegeMediaInfoJson,
                MediaInfoText = "media info",
            }
        );
        await DbContext.SaveChangesAsync();
        var infoService = CreateReleaseInfoService();

        // Act
        await infoService.GenerateNfoAsync(release.Id, null, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseNfo)
            .Include(item => item.ExternalIdentifiers)
            .SingleAsync();

        persistedRelease.ReleaseNfo!.IsGenerated.ShouldBeTrue();
        persistedRelease.ReleaseNfo.FileName.ShouldBe(
            "Die.Fliege.II.Die.Geburt.einer.neuen.Generation.1989.German.AC3D.DL.1080p.BluRay.x264-toto.nfo"
        );
        persistedRelease.ReleaseNfo.Content.ShouldBe(
            """
            Title............: Die Fliege II: Die Geburt einer neuen Generation
            IMDb.............: https://www.imdb.com/title/tt0097368

            Format...........: AVC @ MKV
            Video............: 1920x1040 (2pass) @ 16.5 Mb/s
            Audio............: German AC3 5.1 @ 384 kb/s
            Audio2...........: English AC3 5.1 @ 640 kb/s
            Subtitles........: German Forced / Full, English Full (SRT)
            Runtime..........: 01:44:35
            """
        );
        persistedRelease
            .ExternalIdentifiers.ShouldHaveSingleItem()
            .Source.ShouldBe(ExternalIdentifierSource.Tmdb);
    }

    [Test]
    public async Task GenerateNfoAsync_NfoTemplate_StoresRenderedTemplateWithoutUploads()
    {
        // Arrange
        var release = await AddReleaseAsync("Bearcat.Nfo.Template.2026-GRP");
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = TmdbMediaDatabaseClassName,
            Title = "Bearcat Movie",
        };
        var template = new ForumPostTemplate
        {
            Name = "Own NFO",
            Type = ForumPostTemplateType.Nfo,
            OutputFormat = ForumPostTemplateOutputFormat.PlainText,
            TemplateBody =
                """{{ text.pad_right "Title" 17 "." }}: {{ release.title }}{{ uploads }}""",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        DbContext.ForumPostTemplates.Add(template);
        await DbContext.SaveChangesAsync();
        var infoService = CreateReleaseInfoService();

        // Act
        await infoService.GenerateNfoAsync(release.Id, template.Id, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var persistedNfo = await DbContext.ReleaseNfos.SingleAsync();

        persistedNfo.IsGenerated.ShouldBeTrue();
        persistedNfo.Content.ShouldBe("Title............: Bearcat Movie");
    }

    [Test]
    public async Task GenerateNfoAsync_ReleaseTemplate_ThrowsAndStoresNoNfo()
    {
        // Arrange
        var release = await AddReleaseAsync("Bearcat.Release.Template.2026-GRP");
        var template = new ForumPostTemplate
        {
            Name = "Forum post",
            Type = ForumPostTemplateType.Release,
            OutputFormat = ForumPostTemplateOutputFormat.BBCode,
            TemplateBody = "{{ release.name }}",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        DbContext.ForumPostTemplates.Add(template);
        await DbContext.SaveChangesAsync();
        var infoService = CreateReleaseInfoService();

        // Act
        var action = () =>
            infoService.GenerateNfoAsync(release.Id, template.Id, CancellationToken.None);

        // Assert
        await action.ShouldThrowAsync<InvalidOperationException>();
        DbContext.ChangeTracker.Clear();
        (await DbContext.ReleaseNfos.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task ResolveAsync_LocalNfoEqualsGeneratedNfo_ReplacesGeneratedNfoWithProviderNfo()
    {
        // Arrange
        const string xrelDatabaseClassName = "XrelNfoDatabase";
        const string releaseName = "Bearcat.Generated.Nfo.2026-GRP";
        var releaseFolderPath = CreateTempReleaseFolder();
        await File.WriteAllTextAsync(
            Path.Combine(releaseFolderPath, $"{releaseName}.nfo"),
            "generated\r\nnfo content\r\n"
        );
        var release = await AddReleaseAsync(releaseName, releaseFolderPath);
        release.ReleaseNfo = new DomainReleaseNfo
        {
            FileName = $"{releaseName}.nfo",
            Content = "generated\nnfo content",
            IsGenerated = true,
        };
        await DbContext.SaveChangesAsync();
        var generatedNfoId = release.ReleaseNfo.Id;
        await AddNfoDatabaseRegistrationAsync(xrelDatabaseClassName, isActive: true);
        await AddNfoDatabaseRegistrationAsync(NfoProviderDatabaseClassName, isActive: true);

        SetupNfoDatabase(xrelDatabaseClassName, releaseName, CreateReleaseInfo(releaseName));
        SetupNfoProvider(
            NfoProviderDatabaseClassName,
            releaseName,
            new ReleaseNfo("remote.nfo", "remote nfo content")
        );

        // Act
        await service.ResolveAsync(release.Id, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var persistedNfo = await DbContext.ReleaseNfos.SingleAsync();

        persistedNfo.Id.ShouldBe(generatedNfoId);
        persistedNfo.FileName.ShouldBe("remote.nfo");
        persistedNfo.Content.ShouldBe("remote nfo content");
        persistedNfo.IsGenerated.ShouldBeFalse();

        var nfoFilePath = Directory.GetFiles(releaseFolderPath, "*.nfo").ShouldHaveSingleItem();
        Path.GetFileName(nfoFilePath).ShouldBe("remote.nfo");
        (await File.ReadAllTextAsync(nfoFilePath)).ShouldBe("remote nfo content");
    }

    [Test]
    public async Task ResolveAsync_LocalNfoDiffersFromGeneratedNfo_ReplacesGeneratedNfoWithLocalNfo()
    {
        // Arrange
        const string releaseName = "Bearcat.Generated.Local.2026-GRP";
        var releaseFolderPath = CreateTempReleaseFolder();
        await File.WriteAllTextAsync(
            Path.Combine(releaseFolderPath, "official.nfo"),
            "official nfo content"
        );
        var release = await AddReleaseAsync(releaseName, releaseFolderPath);
        release.ReleaseNfo = new DomainReleaseNfo
        {
            FileName = $"{releaseName}.nfo",
            Content = "generated nfo content",
            IsGenerated = true,
        };
        await DbContext.SaveChangesAsync();
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);

        SetupNfoDatabase(WorkingDatabaseClassName, releaseName, CreateReleaseInfo(releaseName));

        // Act
        await service.ResolveAsync(release.Id, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var persistedNfo = await DbContext.ReleaseNfos.SingleAsync();

        persistedNfo.FileName.ShouldBe("official.nfo");
        persistedNfo.Content.ShouldBe("official nfo content");
        persistedNfo.IsGenerated.ShouldBeFalse();
    }

    [Test]
    public async Task UpdateReleaseInfoAsync_ManualValues_PersistsSceneInfoAndMetadata()
    {
        var release = await AddReleaseAsync("Manual.Release.2026-GRP");
        var infoService = CreateReleaseInfoService();

        await infoService.UpdateReleaseInfoAsync(
            release.Id,
            new EditReleaseInfoData(
                ReleaseName: "Manual.Release.2026-GRP",
                CoverUrl: "https://images.test/cover.jpg",
                Genre: "Drama",
                VideoType: "WEB",
                AudioType: "EAC3",
                SizeNumber: 12,
                SizeUnit: "GB",
                ReleaseDatabaseUrl: null,
                Description: "Manual description"
            ),
            CancellationToken.None
        );

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.Metadata)
            .Include(item => item.ExternalIdentifiers)
            .SingleAsync();

        persistedRelease.ReleaseInfo!.VideoType.ShouldBe("WEB");
        persistedRelease.Metadata!.MetadataDatabaseClassName.ShouldBe(ReleaseMetadata.ManualSource);
        persistedRelease.Metadata.Title.ShouldBe("Manual.Release.2026-GRP");
        persistedRelease.Metadata.Genre.ShouldBe("Drama");
        persistedRelease.Metadata.Description.ShouldBe("Manual description");
        persistedRelease.Metadata.CoverUrl.ShouldBe("https://images.test/cover.jpg");
        persistedRelease.ExternalIdentifiers.ShouldBeEmpty();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ResolveMetadataAsync_SceneMetadata_ResolvesMovieMetadataByImdb(
        bool refreshExisting
    )
    {
        var release = await AddReleaseAsync("Amok.1994.1080p.BluRay.x264-PL3X");
        release.ReleaseContentType = ReleaseContentType.Movie;
        release.PrimaryLanguageCode = "de";
        release.ReleaseNfo = new Entities.ReleaseNfo
        {
            FileName = "amok.nfo",
            Content = "https://www.imdb.com/title/tt0109093/",
        };
        release.ExternalIdentifiers.Add(
            new ReleaseExternalIdentifier
            {
                Type = ExternalIdentifierType.Imdb,
                Value = "tt0109093",
                Source = ExternalIdentifierSource.Nfo,
            }
        );
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = "SrrdbNfoDatabase",
            Title = "Amok",
            CoverUrl = refreshExisting ? "https://images.test/old.jpg" : null,
        };

        const string databaseClassName = "MovieMetadataDatabase";
        DbContext.MediaDatabaseRegistrations.Add(
            new MediaDatabaseRegistration
            {
                MediaDatabaseClassName = databaseClassName,
                SerializedConfig = SerializedConfig,
                IsActive = true,
            }
        );
        await DbContext.SaveChangesAsync();

        var config = new Mock<IMediaMetadataDatabaseConfig>(MockBehavior.Strict).Object;
        var database = new Mock<IMediaMetadataDatabase>(MockBehavior.Strict);
        database.SetupGet(item => item.SupportedMediaKinds).Returns([MediaKind.Movie]);
        database.SetupGet(item => item.ResolutionPriority).Returns(0);
        database.Setup(item => item.DeserializeConfig(SerializedConfig)).Returns(config);
        database
            .Setup(item =>
                item.GetByExternalIdAsync(
                    config,
                    It.Is<MediaMetadataLookup>(lookup =>
                        lookup.MediaKind == MediaKind.Movie
                        && lookup.ImdbId == "tt0109093"
                        && lookup.Title == "Amok"
                        && lookup.Year == 1994
                        && lookup.LanguageCode == "de"
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new MediaMetadata(
                    Title: "Amok",
                    Description: "Description",
                    Genre: "Drama",
                    CoverUrl: "https://images.test/amok.jpg",
                    DatabaseUrl: "https://metadata.test/amok",
                    ImdbId: null,
                    TmdbId: null,
                    TvdbId: null
                )
            );
        metadataDatabaseFactoryMock
            .Setup(factory => factory.Get(databaseClassName))
            .Returns(database.Object);

        var resolved = refreshExisting
            ? await service.RefreshMetadataAsync(release.Id, CancellationToken.None)
            : await service.ResolveAsync(release.Id, CancellationToken.None);

        resolved.ShouldBeTrue();
        DbContext.ChangeTracker.Clear();
        var metadata = await DbContext.ReleaseMetadata.SingleAsync();
        metadata.MetadataDatabaseClassName.ShouldBe(databaseClassName);
        metadata.Title.ShouldBe("Amok");
        metadata.Genre.ShouldBe("Drama");
        metadata.MetadataDatabaseUrl.ShouldBe("https://metadata.test/amok");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ResolveAsync_XrelAndMetadataDatabaseMatch_PrefersMetadataCoverAndKeepsXrelFallbacks(
        bool metadataCoverExists
    )
    {
        var release = await AddReleaseAsync("Bearcat.Movie.2026.1080p.WEB-GRP");
        release.ReleaseContentType = ReleaseContentType.Movie;
        await AddNfoDatabaseRegistrationAsync("XrelNfoDatabase", isActive: true);
        SetupNfoDatabase("XrelNfoDatabase", release.Name, CreateReleaseInfo(release.Name));

        const string databaseClassName = "MovieMetadataDatabase";
        DbContext.MediaDatabaseRegistrations.Add(
            new MediaDatabaseRegistration
            {
                MediaDatabaseClassName = databaseClassName,
                SerializedConfig = SerializedConfig,
                IsActive = true,
            }
        );
        await DbContext.SaveChangesAsync();

        var config = new Mock<IMediaMetadataDatabaseConfig>(MockBehavior.Strict).Object;
        var database = new Mock<IMediaMetadataDatabase>(MockBehavior.Strict);
        database.SetupGet(item => item.SupportedMediaKinds).Returns([MediaKind.Movie]);
        database.SetupGet(item => item.ResolutionPriority).Returns(0);
        database.Setup(item => item.DeserializeConfig(SerializedConfig)).Returns(config);
        database
            .Setup(item =>
                item.GetByExternalIdAsync(
                    config,
                    It.Is<MediaMetadataLookup>(lookup => lookup.ImdbId == "tt1234567"),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new MediaMetadata(
                    Title: "Bearcat Movie",
                    Description: null,
                    Genre: null,
                    CoverUrl: metadataCoverExists
                        ? "https://image.tmdb.org/t/p/w500/bearcat.jpg"
                        : null,
                    DatabaseUrl: "https://www.themoviedb.org/movie/123",
                    ImdbId: null,
                    TmdbId: null,
                    TvdbId: null
                )
            );
        metadataDatabaseFactoryMock
            .Setup(factory => factory.Get(databaseClassName))
            .Returns(database.Object);

        var resolved = await service.ResolveAsync(release.Id, CancellationToken.None);

        resolved.ShouldBeTrue();
        DbContext.ChangeTracker.Clear();
        var releaseInfo = await DbContext.ReleaseInfos.SingleAsync();
        releaseInfo.VideoType.ShouldBe("WEB");
        releaseInfo.AudioType.ShouldBe("AC3");

        var metadata = await DbContext.ReleaseMetadata.SingleAsync();
        metadata.MetadataDatabaseClassName.ShouldBe(databaseClassName);
        metadata.CoverUrl.ShouldBe(
            metadataCoverExists
                ? "https://image.tmdb.org/t/p/w500/bearcat.jpg"
                : "https://uploads2.xrel.to/img_cover/movie123.JPG"
        );
        metadata.Genre.ShouldBe("Drama, Sci-Fi");
        metadata.Description.ShouldBe("Bearcat plot");
    }

    [Test]
    public async Task ResolveAsync_MetadataExistsButReleaseInfoIsMissing_ResolvesReleaseInfoImmediately()
    {
        var release = await AddReleaseAsync(
            "Die.Wolke.2006.GERMAN.1080p.WEB.H264.iNTERNAL-SunDry",
            releaseInfoCheckedAt: DateTime.UtcNow
        );
        release.ReleaseNfo = new Entities.ReleaseNfo
        {
            FileName = "sundry-die.wolke.german.1080p.web.h264.nfo",
            Content = "https://www.imdb.com/title/tt0480083/",
        };
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = "TmdbMetadataDatabase",
            Title = "The Cloud",
            CoverUrl = "https://image.tmdb.org/t/p/w500/cloud.jpg",
        };
        await AddNfoDatabaseRegistrationAsync("XrelNfoDatabase", isActive: true);
        SetupNfoDatabase("XrelNfoDatabase", release.Name, CreateReleaseInfo(release.Name));
        await DbContext.SaveChangesAsync();

        var resolved = await service.ResolveAsync(release.Id, CancellationToken.None);

        resolved.ShouldBeTrue();
        DbContext.ChangeTracker.Clear();
        var releaseInfo = await DbContext
            .ReleaseInfos.Include(info => info.ExternalInfos)
            .SingleAsync();
        releaseInfo.NfoDatabaseClassName.ShouldBe("XrelNfoDatabase");
        releaseInfo.SizeNumber.ShouldBe(12);
        releaseInfo.VideoType.ShouldBe("WEB");
        releaseInfo.ExternalInfos.ShouldHaveSingleItem();
        (await DbContext.ReleaseMetadata.SingleAsync()).MetadataDatabaseClassName.ShouldBe(
            "TmdbMetadataDatabase"
        );
    }

    [Test]
    public async Task ResolveAsync_OtherWorkerStoredReleaseInfoFirst_ReturnsFalseAndKeepsExistingReleaseInfo()
    {
        // Arrange
        var release = await AddReleaseAsync("Bearcat.Race.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);
        var nfoDatabaseMock = SetupNfoDatabase(
            WorkingDatabaseClassName,
            release.Name,
            CreateReleaseInfo(release.Name)
        );
        nfoDatabaseMock
            .Setup(database =>
                database.GetReleaseInfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    release.Name,
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(async () =>
            {
                await AddReleaseInfoFromOtherWorkerAsync(release.Id, release.Name);
                return CreateReleaseInfo(release.Name);
            });
        DbContext.ChangeTracker.Clear();

        // Act
        var resolved = await service.ResolveAsync(release.Id, CancellationToken.None);

        // Assert
        resolved.ShouldBeFalse();

        DbContext.ChangeTracker.Clear();
        var persistedRelease = await DbContext
            .Releases.Include(item => item.ReleaseInfo)
            .Include(item => item.Metadata)
            .Include(item => item.Classification)
            .SingleAsync();
        persistedRelease.ReleaseInfo.ShouldNotBeNull();
        persistedRelease.ReleaseInfo.NfoDatabaseClassName.ShouldBe(OtherWorkerNfoDatabaseClassName);
        persistedRelease.Metadata.ShouldBeNull();
        persistedRelease.Classification.ShouldBeNull();
        persistedRelease.ReleaseInfoCheckedAt.ShouldNotBeNull();
        (await DbContext.ReleaseInfos.CountAsync()).ShouldBe(1);
        (await DbContext.ReleaseExternalInfos.AnyAsync()).ShouldBeFalse();
    }

    [Test]
    public async Task RefreshMetadataAsync_OtherWorkerStoredMetadataFirst_ReturnsFalseAndKeepsExistingMetadata()
    {
        // Arrange
        var release = await AddReleaseAsync("Amok.1994.1080p.BluRay.x264-PL3X");
        release.ReleaseContentType = ReleaseContentType.Movie;
        release.ExternalIdentifiers.Add(
            new ReleaseExternalIdentifier
            {
                Type = ExternalIdentifierType.Imdb,
                Value = "tt0109093",
                Source = ExternalIdentifierSource.Nfo,
            }
        );

        const string databaseClassName = "MovieMetadataDatabase";
        DbContext.MediaDatabaseRegistrations.Add(
            new MediaDatabaseRegistration
            {
                MediaDatabaseClassName = databaseClassName,
                SerializedConfig = SerializedConfig,
                IsActive = true,
            }
        );
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var config = new Mock<IMediaMetadataDatabaseConfig>(MockBehavior.Strict).Object;
        var database = new Mock<IMediaMetadataDatabase>(MockBehavior.Strict);
        database.SetupGet(item => item.SupportedMediaKinds).Returns([MediaKind.Movie]);
        database.SetupGet(item => item.ResolutionPriority).Returns(0);
        database.Setup(item => item.DeserializeConfig(SerializedConfig)).Returns(config);
        database
            .Setup(item =>
                item.GetByExternalIdAsync(
                    config,
                    It.Is<MediaMetadataLookup>(lookup => lookup.ImdbId == "tt0109093"),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(async () =>
            {
                await AddMetadataFromOtherWorkerAsync(release.Id);
                return new MediaMetadata(
                    Title: "Amok",
                    Description: "Description",
                    Genre: "Drama",
                    CoverUrl: "https://images.test/amok.jpg",
                    DatabaseUrl: "https://metadata.test/amok",
                    ImdbId: null,
                    TmdbId: null,
                    TvdbId: null
                );
            });
        metadataDatabaseFactoryMock
            .Setup(factory => factory.Get(databaseClassName))
            .Returns(database.Object);

        // Act
        var resolved = await service.RefreshMetadataAsync(release.Id, CancellationToken.None);

        // Assert
        resolved.ShouldBeFalse();

        DbContext.ChangeTracker.Clear();
        var metadata = await DbContext.ReleaseMetadata.SingleAsync();
        metadata.ReleaseId.ShouldBe(release.Id);
        metadata.MetadataDatabaseClassName.ShouldBe("OtherWorkerMetadataDatabase");
        metadata.Title.ShouldBe("Amok (other worker)");
        var persistedRelease = await DbContext.Releases.SingleAsync();
        persistedRelease.MetadataCheckedAt.ShouldNotBeNull();
    }

    [TestCase(ExternalIdentifierSource.Manual, "movie/12775")]
    [TestCase(ExternalIdentifierSource.Tmdb, null)]
    public async Task RefreshMetadataAsync_TmdbIdentifierExists_OnlyManualTmdbIdentifierIsPassedAsTmdbId(
        ExternalIdentifierSource tmdbIdentifierSource,
        string? expectedLookupTmdbId
    )
    {
        // Arrange
        var release = await AddReleaseAsync("Flesh.and.Blood.1985.1080p.BluRay.x264-GRP");
        release.ReleaseContentType = ReleaseContentType.Movie;

        release.ExternalIdentifiers.Add(
            new ReleaseExternalIdentifier
            {
                Type = ExternalIdentifierType.Tmdb,
                Value = "movie/12775",
                Source = tmdbIdentifierSource,
            }
        );

        const string databaseClassName = "TmdbMetadataDatabase";

        DbContext.MediaDatabaseRegistrations.Add(
            new MediaDatabaseRegistration
            {
                MediaDatabaseClassName = databaseClassName,
                SerializedConfig = SerializedConfig,
                IsActive = true,
            }
        );

        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var lookups = new List<MediaMetadataLookup>();
        var config = new Mock<IMediaMetadataDatabaseConfig>(MockBehavior.Strict).Object;
        var database = new Mock<IMediaMetadataDatabase>();
        database.SetupGet(item => item.SupportedMediaKinds).Returns([MediaKind.Movie]);
        database.Setup(item => item.DeserializeConfig(SerializedConfig)).Returns(config);

        database
            .Setup(item =>
                item.GetByDatabaseIdAsync(
                    config,
                    It.IsAny<MediaMetadataLookup>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<IMediaMetadataDatabaseConfig, MediaMetadataLookup, CancellationToken>(
                (_, lookup, _) => lookups.Add(lookup)
            )
            .ReturnsAsync(CreateFleshAndBloodMetadata());

        database
            .Setup(item =>
                item.GetByTitleAsync(
                    config,
                    It.IsAny<MediaMetadataLookup>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<IMediaMetadataDatabaseConfig, MediaMetadataLookup, CancellationToken>(
                (_, lookup, _) => lookups.Add(lookup)
            )
            .ReturnsAsync(CreateFleshAndBloodMetadata());

        metadataDatabaseFactoryMock
            .Setup(factory => factory.Get(databaseClassName))
            .Returns(database.Object);

        // Act
        var resolved = await service.RefreshMetadataAsync(release.Id, CancellationToken.None);

        // Assert
        resolved.ShouldBeTrue();
        lookups.ShouldHaveSingleItem().TmdbId.ShouldBe(expectedLookupTmdbId);
    }

    [Test]
    public async Task RefreshMetadataAsync_DatabaseReportsIds_StoresThemAsIdentifiersOfTheDatabaseSource()
    {
        // Arrange
        var release = await AddReleaseAsync("Flesh.and.Blood.1985.1080p.BluRay.x264-GRP");
        release.ReleaseContentType = ReleaseContentType.Movie;

        release.ExternalIdentifiers.Add(
            new ReleaseExternalIdentifier
            {
                Type = ExternalIdentifierType.Tmdb,
                Value = "movie/1",
                Source = ExternalIdentifierSource.Tmdb,
            }
        );

        const string databaseClassName = "TmdbMetadataDatabase";

        DbContext.MediaDatabaseRegistrations.Add(
            new MediaDatabaseRegistration
            {
                MediaDatabaseClassName = databaseClassName,
                SerializedConfig = SerializedConfig,
                IsActive = true,
            }
        );

        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var config = new Mock<IMediaMetadataDatabaseConfig>(MockBehavior.Strict).Object;
        var database = new Mock<IMediaMetadataDatabase>(MockBehavior.Strict);
        database.SetupGet(item => item.SupportedMediaKinds).Returns([MediaKind.Movie]);
        database.SetupGet(item => item.ResolutionPriority).Returns(0);
        database.Setup(item => item.DeserializeConfig(SerializedConfig)).Returns(config);

        database
            .Setup(item =>
                item.GetByTitleAsync(
                    config,
                    It.IsAny<MediaMetadataLookup>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(CreateFleshAndBloodMetadata());

        metadataDatabaseFactoryMock
            .Setup(factory => factory.Get(databaseClassName))
            .Returns(database.Object);

        // Act
        await service.RefreshMetadataAsync(release.Id, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();

        var identifiers = await DbContext
            .ReleaseExternalIdentifiers.OrderBy(identifier => identifier.Type)
            .Select(identifier => new
            {
                identifier.Type,
                identifier.Value,
                identifier.Source,
            })
            .ToListAsync();

        identifiers.ShouldBe([
            new
            {
                Type = ExternalIdentifierType.Imdb,
                Value = "tt0089153",
                Source = ExternalIdentifierSource.Tmdb,
            },
            new
            {
                Type = ExternalIdentifierType.Tmdb,
                Value = "movie/12775",
                Source = ExternalIdentifierSource.Tmdb,
            },
        ]);
    }

    [Test]
    public async Task ProcessMissingReleaseInfosAsync_OtherWorkerStoredReleaseInfoFirst_KeepsExistingInfoAndResolvesNextRelease()
    {
        // Arrange
        var conflictingRelease = await AddReleaseAsync("Bearcat.Race.2026-GRP");
        var nextRelease = await AddReleaseAsync("Bearcat.Next.2026-GRP");
        await AddNfoDatabaseRegistrationAsync(WorkingDatabaseClassName, isActive: true);
        var nfoDatabaseMock = SetupNfoDatabase(
            WorkingDatabaseClassName,
            nextRelease.Name,
            CreateReleaseInfo(nextRelease.Name)
        );
        nfoDatabaseMock
            .Setup(database =>
                database.GetReleaseInfoAsync(
                    It.IsAny<INfoDatabaseConfig>(),
                    conflictingRelease.Name,
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(async () =>
            {
                await AddReleaseInfoFromOtherWorkerAsync(
                    conflictingRelease.Id,
                    conflictingRelease.Name
                );
                return CreateReleaseInfo(conflictingRelease.Name);
            });
        DbContext.ChangeTracker.Clear();

        // Act
        await service.ProcessMissingReleaseInfosAsync(CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        var releases = await DbContext
            .Releases.Include(release => release.ReleaseInfo)
            .Include(release => release.Metadata)
            .Include(release => release.Classification)
            .ToDictionaryAsync(release => release.Id);

        var persistedConflictingRelease = releases[conflictingRelease.Id];
        persistedConflictingRelease.ReleaseInfo.ShouldNotBeNull();
        persistedConflictingRelease.ReleaseInfo.NfoDatabaseClassName.ShouldBe(
            OtherWorkerNfoDatabaseClassName
        );
        persistedConflictingRelease.Metadata.ShouldBeNull();
        persistedConflictingRelease.Classification.ShouldBeNull();
        persistedConflictingRelease.ReleaseInfoCheckedAt.ShouldNotBeNull();

        var persistedNextRelease = releases[nextRelease.Id];
        persistedNextRelease.ReleaseInfo.ShouldNotBeNull();
        persistedNextRelease.ReleaseInfo.NfoDatabaseClassName.ShouldBe(WorkingDatabaseClassName);
        persistedNextRelease.Metadata.ShouldNotBeNull();
        persistedNextRelease.Metadata.Title.ShouldBe("Bearcat Movie");
        persistedNextRelease.Classification.ShouldNotBeNull();

        (await DbContext.ReleaseInfos.CountAsync()).ShouldBe(2);
    }

    [Test]
    public async Task DeleteAsync_ReleaseInfoWithExternalInfosExists_RemovesInfoExternalInfosAndMetadata()
    {
        // Arrange
        var release = await AddReleaseAsync("Delete.Info.Release.2026-GRP");
        release.ReleaseInfo = new Entities.ReleaseInfo
        {
            NfoDatabaseClassName = WorkingDatabaseClassName,
            ReleaseName = release.Name,
            ExternalInfos =
            [
                new ReleaseExternalInfo
                {
                    Type = ExternalInfoType.Movie,
                    Title = "Bearcat Movie",
                    Urls =
                    [
                        new ReleaseExternalInfoUrl
                        {
                            Type = UrlType.Imdb,
                            Url = "https://www.imdb.com/title/tt1234567/",
                        },
                    ],
                },
            ],
        };
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = WorkingDatabaseClassName,
            Title = "Bearcat Movie",
        };
        release.ReleaseInfoCheckedAt = DateTime.UtcNow;
        release.MetadataCheckedAt = DateTime.UtcNow;
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        var infoService = CreateReleaseInfoService();

        // Act
        await infoService.DeleteAsync(release.Id, CancellationToken.None);

        // Assert
        DbContext.ChangeTracker.Clear();
        (await DbContext.ReleaseInfos.AnyAsync()).ShouldBeFalse();
        (await DbContext.ReleaseExternalInfos.AnyAsync()).ShouldBeFalse();
        (await DbContext.ReleaseMetadata.AnyAsync()).ShouldBeFalse();
        var persistedRelease = await DbContext.Releases.SingleAsync();
        persistedRelease.ReleaseInfoCheckedAt.ShouldBeNull();
        persistedRelease.MetadataCheckedAt.ShouldBeNull();
    }

    [Test]
    public async Task UpdateReleaseInfoAsync_CoverUrlChanged_RemovesCompletedImageUploads()
    {
        // Arrange
        var release = await AddReleaseAsync("Cover.Change.Release.2026-GRP");
        release.Metadata = new ReleaseMetadata
        {
            MetadataDatabaseClassName = WorkingDatabaseClassName,
            Title = "Cover Change",
            CoverUrl = "https://images.test/old.jpg",
        };
        var imageUploadConfig = new ImageUploadConfig
        {
            Release = release,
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
        DbContext.AddRange(imageUploadConfig, completedUpload, failedUpload);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        var infoService = CreateReleaseInfoService();

        // Act
        await infoService.UpdateReleaseInfoAsync(
            release.Id,
            new EditReleaseInfoData(
                ReleaseName: release.Name,
                CoverUrl: "https://images.test/new.jpg",
                Genre: null,
                VideoType: null,
                AudioType: null,
                SizeNumber: null,
                SizeUnit: null,
                ReleaseDatabaseUrl: null,
                Description: null
            ),
            CancellationToken.None
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var metadata = await DbContext.ReleaseMetadata.SingleAsync();
        metadata.CoverUrl.ShouldBe("https://images.test/new.jpg");
        var remainingUpload = await DbContext.ImageUploads.SingleAsync();
        remainingUpload.Id.ShouldBe(failedUpload.Id);
        (await DbContext.ImageUploadUrls.AnyAsync()).ShouldBeFalse();
    }

    private async Task AddReleaseInfoFromOtherWorkerAsync(int releaseId, string releaseName)
    {
        var otherWorkerDbContext = CreateDbContext();
        otherWorkerDbContext.ReleaseInfos.Add(
            new Entities.ReleaseInfo
            {
                ReleaseId = releaseId,
                NfoDatabaseClassName = OtherWorkerNfoDatabaseClassName,
                ReleaseName = releaseName,
            }
        );
        await otherWorkerDbContext.SaveChangesAsync();
    }

    private async Task AddMetadataFromOtherWorkerAsync(int releaseId)
    {
        var otherWorkerDbContext = CreateDbContext();
        otherWorkerDbContext.ReleaseMetadata.Add(
            new ReleaseMetadata
            {
                ReleaseId = releaseId,
                MetadataDatabaseClassName = "OtherWorkerMetadataDatabase",
                Title = "Amok (other worker)",
            }
        );
        await otherWorkerDbContext.SaveChangesAsync();
    }

    private Mock<INfoDatabase> SetupNfoDatabase(
        string className,
        string expectedReleaseName,
        NfoReleaseInfo? releaseInfo
    )
    {
        var configMock = new Mock<INfoDatabaseConfig>(MockBehavior.Strict);
        var nfoDatabaseMock = new Mock<INfoDatabase>(MockBehavior.Strict);
        nfoDatabaseMock
            .SetupGet(database => database.ResolutionPriority)
            .Returns(className.Equals("XrelNfoDatabase", StringComparison.Ordinal) ? 0 : 100);
        nfoDatabaseMock
            .Setup(database => database.DeserializeConfig(SerializedConfig))
            .Returns(configMock.Object);
        nfoDatabaseMock
            .Setup(database =>
                database.GetReleaseInfoAsync(
                    configMock.Object,
                    expectedReleaseName,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(releaseInfo);
        nfoDatabaseFactoryMock
            .Setup(factory => factory.Get(className))
            .Returns(nfoDatabaseMock.Object);
        nfoDatabasesByClassName[className] = nfoDatabaseMock.Object;

        return nfoDatabaseMock;
    }

    private Mock<INfoDatabase> SetupNfoDatabase(
        IReadOnlyDictionary<string, NfoReleaseInfo?> releaseInfosByReleaseName
    )
    {
        var configMock = new Mock<INfoDatabaseConfig>(MockBehavior.Strict);
        var nfoDatabaseMock = new Mock<INfoDatabase>(MockBehavior.Strict);
        nfoDatabaseMock.SetupGet(database => database.ResolutionPriority).Returns(100);
        nfoDatabaseMock
            .Setup(database => database.DeserializeConfig(SerializedConfig))
            .Returns(configMock.Object);
        nfoDatabaseMock
            .Setup(database =>
                database.GetReleaseInfoAsync(
                    configMock.Object,
                    It.Is<string>(releaseName =>
                        releaseInfosByReleaseName.ContainsKey(releaseName)
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (INfoDatabaseConfig _, string releaseName, CancellationToken _) =>
                    releaseInfosByReleaseName[releaseName]
            );
        nfoDatabaseFactoryMock
            .Setup(factory => factory.Get(WorkingDatabaseClassName))
            .Returns(nfoDatabaseMock.Object);
        nfoDatabasesByClassName[WorkingDatabaseClassName] = nfoDatabaseMock.Object;

        return nfoDatabaseMock;
    }

    private Mock<INfoProvider> SetupNfoProvider(
        string className,
        string expectedReleaseName,
        ReleaseNfo? releaseNfo,
        int nfoResolutionPriority = 100
    )
    {
        var configMock = new Mock<INfoDatabaseConfig>(MockBehavior.Strict);
        var nfoDatabaseMock = new Mock<INfoDatabase>(MockBehavior.Strict);
        var providerMock = nfoDatabaseMock.As<INfoProvider>();
        nfoDatabaseMock.SetupGet(database => database.ResolutionPriority).Returns(100);

        providerMock
            .SetupGet(provider => provider.NfoResolutionPriority)
            .Returns(nfoResolutionPriority);

        nfoDatabaseMock
            .Setup(database => database.DeserializeConfig(SerializedConfig))
            .Returns(configMock.Object);

        providerMock
            .Setup(provider =>
                provider.GetReleaseNfoAsync(
                    configMock.Object,
                    expectedReleaseName,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(releaseNfo);

        nfoDatabaseFactoryMock
            .Setup(factory => factory.Get(className))
            .Returns(nfoDatabaseMock.Object);

        nfoDatabasesByClassName[className] = nfoDatabaseMock.Object;

        return providerMock;
    }

    private async Task AddNfoDatabaseRegistrationAsync(string className, bool isActive)
    {
        var registration = new NfoDatabaseRegistration
        {
            NfoDatabaseClassName = className,
            SerializedConfig = SerializedConfig,
            IsActive = isActive,
        };

        DbContext.NfoDatabaseRegistrations.Add(registration);
        await DbContext.SaveChangesAsync();
    }

    private static MediaMetadata CreateFleshAndBloodMetadata()
    {
        return new MediaMetadata(
            Title: "Flesh+Blood",
            Description: null,
            Genre: null,
            CoverUrl: null,
            DatabaseUrl: "https://www.themoviedb.org/movie/12775",
            ImdbId: "tt0089153",
            TmdbId: "movie/12775",
            TvdbId: null
        );
    }

    private async Task<Release> AddReleaseAsync(
        string name,
        string? releaseFolderPath = null,
        DateTime? releaseInfoCheckedAt = null
    )
    {
        var releaseGroup = await AddReleaseGroupAsync();
        var release = new Release
        {
            Name = name,
            CreatedAt = DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = releaseFolderPath ?? $"/tmp/{name}",
            ReleaseGroupId = releaseGroup.Id,
            ReleaseInfoCheckedAt = releaseInfoCheckedAt,
            ArchiveConfigs = [],
            UploadConfigs = [],
        };

        DbContext.Releases.Add(release);
        await DbContext.SaveChangesAsync();

        return release;
    }

    private string CreateTempReleaseFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bearcat-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        tempReleaseFolders.Add(path);
        return path;
    }

    private async Task<ReleaseGroup> AddReleaseGroupAsync()
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = $"Release group {Guid.NewGuid():N}",
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
            Releases = [],
        };

        DbContext.ReleaseGroups.Add(releaseGroup);
        await DbContext.SaveChangesAsync();

        return releaseGroup;
    }

    private static NfoReleaseInfo CreateReleaseInfo(string releaseName)
    {
        return new NfoReleaseInfo(
            ReleaseName: releaseName,
            ReleaseDatabaseUrl: "https://www.xrel.to/release/123",
            Size: new ReleaseInfoSize(12, "GB"),
            VideoType: "WEB",
            AudioType: "AC3",
            Genre: "Drama, Sci-Fi",
            Description: "Bearcat plot",
            CoverUrl: "https://uploads2.xrel.to/img_cover/movie123.JPG",
            ExternalInfos:
            [
                new ExternalInfo(
                    Type: ExternalInfoType.Movie,
                    Title: "Bearcat Movie",
                    Urls:
                    [
                        new Url(UrlType.Imdb, "https://www.imdb.com/de/title/tt1234567"),
                        new Url(UrlType.Other, "https://www.xrel.to/movie/123"),
                    ]
                ),
            ],
            ContentKind: ExternalInfoType.Movie
        );
    }

    private ReleaseInfoService CreateReleaseInfoService()
    {
        return new ReleaseInfoService(
            new ReleaseInfoRepository(DbContext, DbContext, NoOpSecretProtector.Instance),
            new ReleaseClassificationService(
                new ReleaseClassificationRepository(DbContext),
                CreateTimeProvider(),
                new Mock<ILogger<ReleaseClassificationService>>().Object
            ),
            CreateForumPostRenderService(),
            new ForumPostTemplateRepository(DbContext, DbContext),
            new Mock<ILogger<ReleaseInfoService>>().Object
        );
    }

    private ForumPostRenderService CreateForumPostRenderService()
    {
        var releaseReadRepository = new ReleaseReadRepository(
            ReadDbContext,
            Mock.Of<IArchiverFactory>(factory => factory.GetArchivers() == new List<ArchiverDto>()),
            Mock.Of<ILinkCrypterFactory>(),
            Mock.Of<IHosterFactory>()
        );
        var mediaMetadataDatabasesByClassName = new Dictionary<string, IMediaMetadataDatabase>
        {
            [TmdbMediaDatabaseClassName] = Mock.Of<IMediaMetadataDatabase>(),
        };
        var renderModelBuilder = new ReleaseForumPostRenderModelBuilder(
            releaseReadRepository: releaseReadRepository,
            uploadRepository: releaseReadRepository,
            imageLinkRepository: releaseReadRepository,
            mediaMetadataDatabaseFactory: Mock.Of<IMediaMetadataDatabaseFactory>(factory =>
                factory.GetByClassName() == mediaMetadataDatabasesByClassName
            )
        );
        var renderSource = new ReleaseForumPostRenderSource(
            renderModelBuilder,
            Mock.Of<IDistributionSiteRegistrationReadRepository>()
        );

        return new ForumPostRenderService(
            new ForumPostTemplateRepository(DbContext, DbContext),
            [renderSource, new ReleaseNfoRenderSource(renderModelBuilder)]
        );
    }

    private static TimeProvider CreateTimeProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["LocalTimezone"] = "UTC" })
            .Build();

        return new TimeProvider(configuration);
    }
}
