using Bearcat.Abstractions.MediaMetadataDatabase;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleaseCollections;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using Shouldly;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.IntegrationTest.UseCases.ManageReleaseCollections;

public class ReleaseCollectionAssignmentServiceTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private ReleaseCollectionRepository repository = null!;
    private ReleaseCollectionAssignmentService assignmentService = null!;

    [SetUp]
    public void Setup()
    {
        repository = new ReleaseCollectionRepository(
            dbRead: DbContext,
            dbWrite: DbContext,
            metadataDatabaseFactory: Mock.Of<IMediaMetadataDatabaseFactory>()
        );
        assignmentService = new ReleaseCollectionAssignmentService(
            writeRepository: repository,
            timeProvider: CreateTimeProvider()
        );
    }

    [Test]
    public async Task AssignFromTemplateAsync_SameSeason_GroupsEpisodesByCodecAndEdition()
    {
        // Arrange
        var releaseGroup = await AddReleaseGroupAsync("Series");

        var template = new ReleaseTemplate
        {
            ReleaseGroupId = releaseGroup.Id,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        var first = new Release { Name = "Show.S01E01.Der.Anfang.German.1080p.WEB.x264-GRP" };
        var second = new Release { Name = "Show.S01E02.German.1080p.WEB.x264-GRP" };
        var x265 = new Release { Name = "Show.S01E01.Der.Anfang.German.1080p.WEB.x265-GRP" };
        var uncut = new Release { Name = "Show.S01E01.Der.Anfang.UNCUT.German.1080p.WEB.x264-GRP" };

        // Act
        foreach (var release in new[] { first, second, x265, uncut })
        {
            await assignmentService.AssignFromTemplateAsync(release, template, []);
        }

        await repository.SaveChangesAsync();

        // Assert
        first.ReleaseCollection.ShouldNotBeNull();
        second.ReleaseCollection.ShouldBeSameAs(first.ReleaseCollection);
        x265.ReleaseCollection.ShouldNotBeNull();
        x265.ReleaseCollection.ShouldNotBeSameAs(first.ReleaseCollection);
        uncut.ReleaseCollection.ShouldNotBeNull();
        uncut.ReleaseCollection.ShouldNotBeSameAs(first.ReleaseCollection);
        (await DbContext.ReleaseCollections.CountAsync()).ShouldBe(3);
    }

    [Test]
    public async Task AssignFromTemplateAsync_CollectionRenamedByUser_AssignsNextEpisodeToRenamedCollection()
    {
        // Arrange
        var releaseGroup = await AddReleaseGroupAsync("Series");

        var template = new ReleaseTemplate
        {
            ReleaseGroupId = releaseGroup.Id,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
        };

        var firstEpisode = new Release { Name = "Show.S01E01.German.1080p.WEB.x264-GRP" };
        var secondEpisode = new Release { Name = "Show.S01E02.German.1080p.WEB.x264-GRP" };
        await assignmentService.AssignFromTemplateAsync(firstEpisode, template, []);
        await repository.SaveChangesAsync();
        firstEpisode.ReleaseCollection!.Name = "Show.S01.German.DL.1080p.WEB.x264-GRP";
        await repository.SaveChangesAsync();

        var assignmentServiceOfNextRun = new ReleaseCollectionAssignmentService(
            writeRepository: repository,
            timeProvider: CreateTimeProvider()
        );

        // Act
        await assignmentServiceOfNextRun.AssignFromTemplateAsync(secondEpisode, template, []);
        await repository.SaveChangesAsync();

        // Assert
        secondEpisode.ReleaseCollection.ShouldNotBeNull();
        secondEpisode.ReleaseCollection.ShouldBeSameAs(firstEpisode.ReleaseCollection);
        secondEpisode.ReleaseCollection.Name.ShouldBe("Show.S01.German.DL.1080p.WEB.x264-GRP");
        (await DbContext.ReleaseCollections.CountAsync()).ShouldBe(1);
    }

    [Test]
    public async Task AssignFromTemplateAsync_CollectionWithSameNameInSameReleaseGroup_AssignsReleaseToExistingCollection()
    {
        // Arrange
        var releaseGroup = await AddReleaseGroupAsync("Series");
        var existingCollection = await AddCollectionAsync(
            releaseGroup,
            name: "HOSTAGE s01",
            key: "hostage.s01.other"
        );
        var release = new Release { Name = "Hostage.S01E01.German.1080p.WEB.x264-GRP" };

        // Act
        await assignmentService.AssignFromTemplateAsync(
            release: release,
            releaseTemplate: CreateReleaseTemplate(releaseGroup.Id),
            uploadConfigMatches: [],
            cancellationToken: CancellationToken.None
        );
        await repository.SaveChangesAsync();

        // Assert
        release.ReleaseCollection.ShouldBeSameAs(existingCollection);
        (await DbContext.ReleaseCollections.CountAsync()).ShouldBe(1);
    }

    [Test]
    [TestCase("Hostage S01", "hostage.s01.other")]
    [TestCase("Renamed collection", "hostage.s01.german.1080p.web.x264.grp")]
    public async Task AssignFromTemplateAsync_CollectionInOtherReleaseGroup_AssignsReleaseToExistingCollection(
        string collectionName,
        string collectionKey
    )
    {
        // Arrange
        var otherReleaseGroup = await AddReleaseGroupAsync("Other series");
        var releaseGroup = await AddReleaseGroupAsync("Series");
        var existingCollection = await AddCollectionAsync(
            otherReleaseGroup,
            name: collectionName,
            key: collectionKey
        );
        var release = new Release { Name = "Hostage.S01E01.German.1080p.WEB.x264-GRP" };

        // Act
        await assignmentService.AssignFromTemplateAsync(
            release: release,
            releaseTemplate: CreateReleaseTemplate(releaseGroup.Id),
            uploadConfigMatches: [],
            cancellationToken: CancellationToken.None
        );
        await repository.SaveChangesAsync();

        // Assert
        release.ReleaseCollection.ShouldBeSameAs(existingCollection);
        (await DbContext.ReleaseCollections.CountAsync()).ShouldBe(1);
    }

    [Test]
    public async Task AssignFromTemplateAsync_ReleasesOfSameBatchWithDifferentKeysAndSameName_CreatesOneCollection()
    {
        // Arrange
        var releaseGroup = await AddReleaseGroupAsync("Series");
        var releaseTemplate = CreateReleaseTemplate(releaseGroup.Id);
        var firstRelease = new Release { Name = "Hostage.S01E01.German.1080p.WEB.x264-GRP" };
        var secondRelease = new Release { Name = "Hostage.S01E02.German.720p.WEB.x264-GRP" };

        // Act
        await assignmentService.AssignFromTemplateAsync(
            release: firstRelease,
            releaseTemplate: releaseTemplate,
            uploadConfigMatches: [],
            cancellationToken: CancellationToken.None
        );
        await assignmentService.AssignFromTemplateAsync(
            release: secondRelease,
            releaseTemplate: releaseTemplate,
            uploadConfigMatches: [],
            cancellationToken: CancellationToken.None
        );
        await repository.SaveChangesAsync();

        // Assert
        firstRelease.ReleaseCollection.ShouldNotBeNull();
        secondRelease.ReleaseCollection.ShouldBeSameAs(firstRelease.ReleaseCollection);
        (await DbContext.ReleaseCollections.CountAsync()).ShouldBe(1);
    }

    private static ReleaseTemplate CreateReleaseTemplate(int releaseGroupId)
    {
        return new ReleaseTemplate
        {
            ReleaseGroupId = releaseGroupId,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            ReleaseCollectionDetectionMode = ReleaseCollectionDetectionMode.SeriesEpisodePattern,
            ReleaseCollectionKeyTemplate = "{title}.S{season}.{variant}",
            ReleaseCollectionNameTemplate = "{title:dotToSpace} S{season}",
        };
    }

    private async Task<ReleaseCollection> AddCollectionAsync(
        ReleaseGroup releaseGroup,
        string name,
        string key
    )
    {
        var releaseCollection = new ReleaseCollection
        {
            ReleaseGroup = releaseGroup,
            Name = name,
            Key = key,
            ReleaseContentType = ReleaseContentType.TvShowEpisode,
            CreatedAt = DateTime.UtcNow,
        };

        DbContext.ReleaseCollections.Add(releaseCollection);
        await DbContext.SaveChangesAsync();

        return releaseCollection;
    }

    private async Task<ReleaseGroup> AddReleaseGroupAsync(string name)
    {
        var releaseGroup = new ReleaseGroup
        {
            Name = name,
            EnableAutomaticReuploads = false,
            NumberOfHoursUntilReupload = 24,
        };

        DbContext.ReleaseGroups.Add(releaseGroup);
        await DbContext.SaveChangesAsync();

        return releaseGroup;
    }

    private static TimeProvider CreateTimeProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["LocalTimezone"] = "UTC" })
            .Build();

        return new TimeProvider(configuration);
    }
}
