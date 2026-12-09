using Bearcat.Abstractions.DistributionSite;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Moq;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class AutoForumPostingRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private const string ForumClassName = "TestForum";
    private const string BlogClassName = "TestBlog";

    private static readonly DateTime Now = new(2026, 9, 26, 12, 0, 0, 123, DateTimeKind.Utc);

    private AutoForumPostingRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        var readDbContext = CreateDbContext();
        readDbContext.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var distributionSiteFactoryMock = new Mock<IDistributionSiteFactory>(MockBehavior.Strict);
        distributionSiteFactoryMock
            .Setup(factory => factory.GetDistributionSites())
            .Returns([
                new DistributionSiteDto(
                    Name: "Test forum",
                    ClassName: ForumClassName,
                    Kind: DistributionSiteKind.Forum,
                    ContentFormat: PostContentFormat.BBCode,
                    ConfigurationFields: []
                ),
                new DistributionSiteDto(
                    Name: "Test blog",
                    ClassName: BlogClassName,
                    Kind: DistributionSiteKind.Blog,
                    ContentFormat: PostContentFormat.Html,
                    ConfigurationFields: []
                ),
            ]);

        repository = new AutoForumPostingRepository(
            dbRead: readDbContext,
            dbWrite: CreateDbContext(),
            distributionSiteFactory: distributionSiteFactoryMock.Object,
            timeProvider: new ControllableTimeProvider(Now)
        );
    }

    [Test]
    public async Task GetRegistrationsWithEnabledRulesAsync_SeveralRegistrations_ReturnsActiveKnownSitesWithEnabledRulesInSortOrder()
    {
        // Arrange
        var template = AddForumPostTemplate("Release post");
        var secondForum = AddRegistration("Forum B", enableAutomaticPosting: true);
        var secondForumLastRule = AddRule(secondForum, template, "Last", sortOrder: 2);
        AddRule(secondForum, template, "Disabled", sortOrder: 1, isEnabled: false);
        var secondForumFirstRule = AddRule(
            registration: secondForum,
            template: template,
            name: "First",
            sortOrder: 0,
            conditionJson: "{\"kind\":\"Café\"}"
        );
        var secondForumTiedRule = AddRule(secondForum, template, "Tied", sortOrder: 0);
        var firstForum = AddRegistration("Forum A", stripDotsForThreadSearch: false);
        var firstForumRule = AddRule(firstForum, template, "Only", sortOrder: 0);
        var inactiveForum = AddRegistration("Forum C", isActive: false);
        AddRule(inactiveForum, template, "Inactive", sortOrder: 0);
        var blog = AddRegistration("Blog", className: BlogClassName);
        var blogRule = AddRule(blog, template, "Blog rule", sortOrder: 0);
        var unknownSite = AddRegistration("Unknown", className: "RemovedSite");
        AddRule(unknownSite, template, "Unknown rule", sortOrder: 0);
        var forumWithoutEnabledRules = AddRegistration("Forum D");
        AddRule(forumWithoutEnabledRules, template, "Disabled", sortOrder: 0, isEnabled: false);
        AddRegistration("Forum E");
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetRegistrationsWithEnabledRulesAsync(CancellationToken.None);

        // Assert
        result.Count.ShouldBe(3);
        result[0].DistributionSiteRegistrationId.ShouldBe(blog.Id);
        result[0].Kind.ShouldBe(DistributionSiteKind.Blog);
        result[0].EnabledRules.Select(rule => rule.Id).ShouldBe([blogRule.Id]);
        result[1].DistributionSiteRegistrationId.ShouldBe(firstForum.Id);
        result[1].Name.ShouldBe("Forum A");
        result[1].Kind.ShouldBe(DistributionSiteKind.Forum);
        result[1].EnableAutomaticPosting.ShouldBeFalse();
        result[1].StripDotsForThreadSearch.ShouldBeFalse();
        result[1].EnabledRules.Select(rule => rule.Id).ShouldBe([firstForumRule.Id]);
        result[2].DistributionSiteRegistrationId.ShouldBe(secondForum.Id);
        result[2].Name.ShouldBe("Forum B");
        result[2].EnableAutomaticPosting.ShouldBeTrue();
        result[2].StripDotsForThreadSearch.ShouldBeTrue();
        result[2]
            .EnabledRules.Select(rule => rule.Id)
            .ShouldBe([secondForumFirstRule.Id, secondForumTiedRule.Id, secondForumLastRule.Id]);
        result[2].EnabledRules[0].ConditionJson.ShouldBe("{\"kind\":\"Café\"}");
        result[2].EnabledRules[0].ForumPostTemplateId.ShouldBe(template.Id);
        result[2].EnabledRules[0].ForumPostTemplate.Type.ShouldBe(ForumPostTemplateType.Release);
    }

    [Test]
    public async Task GetQueuedReleaseIdsAsync_ReleasesWithDifferentUploadProgress_ReturnsReleasesWithUploadsNewerThanLastPost()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var neverPostedRelease = AddRelease("Bearcat.Release.001");
        AddUpload(
            AddUploadConfig(neverPostedRelease, hoster),
            new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc)
        );
        var postedAtSameTimeRelease = AddRelease(
            "Bearcat.Release.002",
            uploadsPostedAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            AddUploadConfig(postedAtSameTimeRelease, hoster),
            new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        var reuploadedAfterPostRelease = AddRelease(
            "Bearcat.Release.003",
            uploadsPostedAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            AddUploadConfig(reuploadedAfterPostRelease, hoster),
            new DateTime(2026, 9, 1, 10, 0, 0, 500, DateTimeKind.Utc)
        );
        var latestUploadPendingRelease = AddRelease("Bearcat.Release.004");
        var latestUploadPendingUploadConfig = AddUploadConfig(latestUploadPendingRelease, hoster);
        AddUpload(
            latestUploadPendingUploadConfig,
            new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig: latestUploadPendingUploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Pending,
            createdAt: new DateTime(2026, 9, 1, 9, 0, 0, 1, DateTimeKind.Utc)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetQueuedReleaseIdsAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([neverPostedRelease.Id, reuploadedAfterPostRelease.Id]);
    }

    [Test]
    public async Task GetQueuedReleaseIdsAsync_PostedReleasesWithContentChangesOfEverySource_ReturnsReleasesWithContentChangeNewerThanUploadsPostedAt()
    {
        // Arrange
        var releasesWithNewerContentChange = AddPostedReleasesWithContentChangesOfEverySource();
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetQueuedReleaseIdsAsync(CancellationToken.None);

        // Assert
        result.ShouldBe(
            releasesWithNewerContentChange.Select(release => release.Id).Order().ToList()
        );
    }

    [Test]
    public async Task GetQueuedReleaseIdsAsync_PostedReleasesWithContentChangesOfEverySource_MatchesReleasesWithLatestPostContentChangeNewerThanUploadsPostedAt()
    {
        // Arrange
        AddPostedReleasesWithContentChangesOfEverySource();
        await DbContext.SaveChangesAsync();
        var postedReleases = await DbContext
            .Releases.Where(release => release.UploadsPostedAt != null)
            .Select(release => new { release.Id, UploadsPostedAt = release.UploadsPostedAt!.Value })
            .ToListAsync();
        var latestPostContentChangeTimes = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.Release,
            entityIds: postedReleases.Select(release => release.Id).ToList(),
            cancellationToken: CancellationToken.None
        );
        var releaseIdsWithNewerContentChange = postedReleases
            .Where(release =>
                latestPostContentChangeTimes.TryGetValue(release.Id, out var changedAt)
                && changedAt > release.UploadsPostedAt
            )
            .Select(release => release.Id)
            .Order()
            .ToList();

        // Act
        var result = await repository.GetQueuedReleaseIdsAsync(CancellationToken.None);

        // Assert
        releaseIdsWithNewerContentChange.ShouldNotBeEmpty();
        result.ShouldBe(releaseIdsWithNewerContentChange);
    }

    [Test]
    public async Task GetPostedLocationsAsync_RequestedReleases_ReturnsOnlyReleasePostedLocationsOrderedById()
    {
        // Arrange
        var template = AddForumPostTemplate("Release post");
        var registration = AddRegistration("Forum A");
        var release = AddRelease("Bearcat.Release.001");
        var releaseWithoutLocations = AddRelease("Bearcat.Release.002");
        var otherRelease = AddRelease("Bearcat.Release.003");
        var collection = AddReleaseCollection("Bearcat.Collection");
        var forumLocation = AddPostedLocation(
            url: "https://forum.example/threads/1",
            release: release,
            registration: registration,
            template: template,
            createdAt: new DateTime(2026, 9, 1, 23, 59, 59, 999, DateTimeKind.Utc),
            contentUpdatedAt: new DateTime(2026, 9, 2, 0, 0, 0, 1, DateTimeKind.Utc)
        );
        var manualLocation = AddPostedLocation(
            url: "https://blog.example/post/1",
            release: release,
            createdAt: new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc)
        );
        AddPostedLocation("https://forum.example/threads/2", release: otherRelease);
        AddPostedLocation("https://forum.example/threads/3", collection: collection);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetPostedLocationsAsync(
            entityType: ForumPostTemplateType.Release,
            entityIds: [release.Id, releaseWithoutLocations.Id],
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe([
            new AutoPostPostedLocation(
                PostedLocationId: forumLocation.Id,
                EntityId: release.Id,
                DistributionSiteRegistrationId: registration.Id,
                ForumPostTemplateId: template.Id,
                Url: "https://forum.example/threads/1",
                CreatedAt: new DateTime(2026, 9, 1, 23, 59, 59, 999, DateTimeKind.Utc),
                ContentUpdatedAt: new DateTime(2026, 9, 2, 0, 0, 0, 1, DateTimeKind.Utc)
            ),
            new AutoPostPostedLocation(
                PostedLocationId: manualLocation.Id,
                EntityId: release.Id,
                DistributionSiteRegistrationId: null,
                ForumPostTemplateId: null,
                Url: "https://blog.example/post/1",
                CreatedAt: new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
                ContentUpdatedAt: null
            ),
        ]);
    }

    [Test]
    public async Task GetLatestPostContentChangeTimesAsync_SeveralCompletedUploadsPerRelease_ReturnsLatestCountedCompletionPerRelease()
    {
        // Arrange
        var activeHoster = CreateHosterRegistration("Alpha", isActive: true);
        var inactiveHoster = CreateHosterRegistration("Beta", isActive: false);
        var firstRelease = AddRelease("Bearcat.Release.001");
        var firstReleaseMainUploadConfig = AddUploadConfig(firstRelease, activeHoster);
        var firstReleaseMirrorUploadConfig = AddUploadConfig(firstRelease, activeHoster);
        AddUpload(
            firstReleaseMainUploadConfig,
            new DateTime(2026, 9, 3, 23, 59, 59, 999, DateTimeKind.Utc)
        );
        AddUpload(
            firstReleaseMainUploadConfig,
            new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            firstReleaseMirrorUploadConfig,
            new DateTime(2026, 9, 4, 0, 0, 0, 1, DateTimeKind.Utc)
        );
        AddUpload(
            firstReleaseMirrorUploadConfig,
            new DateTime(2026, 8, 30, 12, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig: firstReleaseMainUploadConfig,
            uploadedAt: new DateTime(2026, 9, 10, 0, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Failed
        );
        AddUpload(
            AddUploadConfig(firstRelease, inactiveHoster),
            new DateTime(2026, 9, 11, 0, 0, 0, DateTimeKind.Utc)
        );
        var collectionSlotUploadConfig = AddUploadConfig(firstRelease, activeHoster);
        collectionSlotUploadConfig.CollectionUploadSlot = new CollectionUploadSlot
        {
            ReleaseCollection = AddReleaseCollection("Bearcat.Collection"),
            Key = "forum-a",
            Name = "Forum A",
        };
        AddUpload(collectionSlotUploadConfig, new DateTime(2026, 9, 12, 0, 0, 0, DateTimeKind.Utc));
        var secondRelease = AddRelease("Bearcat.Release.002");
        var secondReleaseUploadConfig = AddUploadConfig(secondRelease, activeHoster);
        AddUpload(
            secondReleaseUploadConfig,
            new DateTime(2026, 9, 2, 9, 59, 59, 900, DateTimeKind.Utc)
        );
        AddUpload(
            secondReleaseUploadConfig,
            new DateTime(2026, 9, 2, 10, 0, 0, 500, DateTimeKind.Utc)
        );
        AddUpload(secondReleaseUploadConfig, new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc));
        var pendingRelease = AddRelease("Bearcat.Release.003");
        AddUpload(
            uploadConfig: AddUploadConfig(pendingRelease, activeHoster),
            uploadedAt: null,
            uploadState: UploadState.Pending
        );
        var notRequestedRelease = AddRelease("Bearcat.Release.004");
        AddUpload(
            AddUploadConfig(notRequestedRelease, activeHoster),
            new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.Release,
            entityIds: [firstRelease.Id, secondRelease.Id, pendingRelease.Id],
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new Dictionary<int, DateTime>
            {
                [firstRelease.Id] = new DateTime(2026, 9, 4, 0, 0, 0, 1, DateTimeKind.Utc),
                [secondRelease.Id] = new DateTime(2026, 9, 2, 10, 0, 0, 500, DateTimeKind.Utc),
            },
            ignoreOrder: true
        );
    }

    [Test]
    public async Task GetUpdateTargetAsync_ReleasePostedLocation_ReturnsReleaseAsTarget()
    {
        // Arrange
        var template = AddForumPostTemplate("Release post");
        var registration = AddRegistration("Forum A");
        var release = AddRelease("Bearcat.Release.001");
        var postedLocation = AddPostedLocation(
            url: "https://forum.example/threads/1",
            release: release,
            registration: registration,
            template: template
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUpdateTargetAsync(
            postedLocation.Id,
            CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new AutoPostUpdateTarget(
                PostedLocationId: postedLocation.Id,
                EntityType: ForumPostTemplateType.Release,
                EntityId: release.Id,
                EntityName: "Bearcat.Release.001",
                DistributionSiteRegistrationId: registration.Id,
                DistributionSiteRegistrationName: "Forum A",
                PostedUrl: "https://forum.example/threads/1",
                ForumPostTemplateId: template.Id
            )
        );
    }

    [Test]
    public async Task GetUpdateTargetAsync_CollectionPostedLocation_ReturnsCollectionAsTarget()
    {
        // Arrange
        var registration = AddRegistration("Forum A");
        var collection = AddReleaseCollection("Bearcat.Collection");
        var postedLocation = AddPostedLocation(
            url: "https://forum.example/threads/1",
            collection: collection,
            registration: registration
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetUpdateTargetAsync(
            postedLocation.Id,
            CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new AutoPostUpdateTarget(
                PostedLocationId: postedLocation.Id,
                EntityType: ForumPostTemplateType.ReleaseCollection,
                EntityId: collection.Id,
                EntityName: "Bearcat.Collection",
                DistributionSiteRegistrationId: registration.Id,
                DistributionSiteRegistrationName: "Forum A",
                PostedUrl: "https://forum.example/threads/1",
                ForumPostTemplateId: null
            )
        );
    }

    [Test]
    public async Task RecordPostedLocationAsync_ValidValues_StoresTrimmedUrlAndTimestamps()
    {
        // Arrange
        var template = AddForumPostTemplate("Release post");
        var registration = AddRegistration("Forum A");
        var release = AddRelease("Bearcat.Release.001");
        await DbContext.SaveChangesAsync();

        // Act
        await repository.RecordPostedLocationAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: release.Id,
            distributionSiteRegistrationId: registration.Id,
            url: "  https://forum.example/threads/1 ",
            forumPostTemplateId: template.Id,
            cancellationToken: CancellationToken.None
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        var postedLocation = await DbContext.PostedLocations.SingleAsync();
        postedLocation.ReleaseId.ShouldBe(release.Id);
        postedLocation.ReleaseCollectionId.ShouldBeNull();
        postedLocation.DistributionSiteRegistrationId.ShouldBe(registration.Id);
        postedLocation.ForumPostTemplateId.ShouldBe(template.Id);
        postedLocation.Url.ShouldBe("https://forum.example/threads/1");
        postedLocation.CreatedAt.ShouldBe(Now);
        postedLocation.ContentUpdatedAt.ShouldBe(Now);
    }

    [Test]
    public async Task GetQueuedReleaseCollectionIdsAsync_CollectionsWithDifferentUploadProgress_ReturnsCollectionsWithSlotUploadsNewerThanLastPost()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var neverPostedCollection = AddReleaseCollection("Bearcat.Collection.001");
        AddUpload(
            AddCollectionSlotUploadConfig(neverPostedCollection, hoster),
            new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc)
        );
        var postedAfterUploadCollection = AddReleaseCollection(
            "Bearcat.Collection.002",
            uploadsPostedAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            AddCollectionSlotUploadConfig(postedAfterUploadCollection, hoster),
            new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc)
        );
        var newEpisodeAfterPostCollection = AddReleaseCollection(
            "Bearcat.Collection.003",
            uploadsPostedAt: new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            AddCollectionSlotUploadConfig(newEpisodeAfterPostCollection, hoster),
            new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc)
        );
        AddUpload(
            AddCollectionSlotUploadConfig(newEpisodeAfterPostCollection, hoster),
            new DateTime(2026, 9, 2, 9, 0, 0, DateTimeKind.Utc)
        );
        var collectionWithOnlyReleaseUploads = AddReleaseCollection("Bearcat.Collection.004");
        var memberRelease = AddRelease("Bearcat.Collection.004.E01");
        memberRelease.ReleaseCollection = collectionWithOnlyReleaseUploads;
        AddUpload(
            AddUploadConfig(memberRelease, hoster),
            new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetQueuedReleaseCollectionIdsAsync(CancellationToken.None);

        // Assert
        result.ShouldBe([neverPostedCollection.Id, newEpisodeAfterPostCollection.Id]);
    }

    [Test]
    public async Task GetQueuedReleaseCollectionIdsAsync_PostedCollectionsWithContentChangesOfEverySource_ReturnsCollectionsWithContentChangeNewerThanUploadsPostedAt()
    {
        // Arrange
        var collectionsWithNewerContentChange =
            AddPostedReleaseCollectionsWithContentChangesOfEverySource();
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetQueuedReleaseCollectionIdsAsync(CancellationToken.None);

        // Assert
        result.ShouldBe(
            collectionsWithNewerContentChange.Select(collection => collection.Id).Order().ToList()
        );
    }

    [Test]
    public async Task GetQueuedReleaseCollectionIdsAsync_PostedCollectionsWithContentChangesOfEverySource_MatchesCollectionsWithLatestPostContentChangeNewerThanUploadsPostedAt()
    {
        // Arrange
        AddPostedReleaseCollectionsWithContentChangesOfEverySource();
        await DbContext.SaveChangesAsync();
        var postedCollections = await DbContext
            .ReleaseCollections.Where(collection => collection.UploadsPostedAt != null)
            .Select(collection => new
            {
                collection.Id,
                UploadsPostedAt = collection.UploadsPostedAt!.Value,
            })
            .ToListAsync();
        var latestPostContentChangeTimes = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityIds: postedCollections.Select(collection => collection.Id).ToList(),
            cancellationToken: CancellationToken.None
        );
        var collectionIdsWithNewerContentChange = postedCollections
            .Where(collection =>
                latestPostContentChangeTimes.TryGetValue(collection.Id, out var changedAt)
                && changedAt > collection.UploadsPostedAt
            )
            .Select(collection => collection.Id)
            .Order()
            .ToList();

        // Act
        var result = await repository.GetQueuedReleaseCollectionIdsAsync(CancellationToken.None);

        // Assert
        collectionIdsWithNewerContentChange.ShouldNotBeEmpty();
        result.ShouldBe(collectionIdsWithNewerContentChange);
    }

    [Test]
    public async Task GetLatestPostContentChangeTimesAsync_CollectionSlotUploads_ReturnsLatestCountedCompletionPerCollection()
    {
        // Arrange
        var activeHoster = CreateHosterRegistration("Alpha", isActive: true);
        var inactiveHoster = CreateHosterRegistration("Beta", isActive: false);
        var firstCollection = AddReleaseCollection("Bearcat.Collection.001");
        var firstEpisodeUploadConfig = AddCollectionSlotUploadConfig(firstCollection, activeHoster);
        AddUpload(firstEpisodeUploadConfig, new DateTime(2026, 9, 3, 12, 0, 0, DateTimeKind.Utc));
        AddUpload(
            AddCollectionSlotUploadConfig(firstCollection, activeHoster),
            new DateTime(2026, 9, 4, 12, 0, 0, 1, DateTimeKind.Utc)
        );
        AddUpload(
            uploadConfig: firstEpisodeUploadConfig,
            uploadedAt: new DateTime(2026, 9, 10, 0, 0, 0, DateTimeKind.Utc),
            uploadState: UploadState.Failed
        );
        AddUpload(
            AddCollectionSlotUploadConfig(firstCollection, inactiveHoster),
            new DateTime(2026, 9, 11, 0, 0, 0, DateTimeKind.Utc)
        );
        var memberRelease = AddRelease("Bearcat.Collection.001.Member");
        memberRelease.ReleaseCollection = firstCollection;
        AddUpload(
            AddUploadConfig(memberRelease, activeHoster),
            new DateTime(2026, 9, 12, 0, 0, 0, DateTimeKind.Utc)
        );
        var secondCollection = AddReleaseCollection("Bearcat.Collection.002");
        AddUpload(
            AddCollectionSlotUploadConfig(secondCollection, activeHoster),
            new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc)
        );
        var notRequestedCollection = AddReleaseCollection("Bearcat.Collection.003");
        AddUpload(
            AddCollectionSlotUploadConfig(notRequestedCollection, activeHoster),
            new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc)
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityIds: [firstCollection.Id, secondCollection.Id],
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new Dictionary<int, DateTime>
            {
                [firstCollection.Id] = new DateTime(2026, 9, 4, 12, 0, 0, 1, DateTimeKind.Utc),
                [secondCollection.Id] = new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc),
            },
            ignoreOrder: true
        );
    }

    [Test]
    public async Task GetLatestPostContentChangeTimesAsync_ReleaseWithContainersImageUploadsAndRequeueAfterUpload_ReturnsLatestCountedChangePerRelease()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var activeLinkCrypter = CreateLinkCrypterRegistration("Crypter A", isActive: true);
        var inactiveLinkCrypter = CreateLinkCrypterRegistration("Crypter B", isActive: false);
        var activeImageHoster = CreateImageHosterRegistration("Images A", isActive: true);
        var inactiveImageHoster = CreateImageHosterRegistration("Images B", isActive: false);
        var uploadedAt = new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);

        var containerAddedRelease = AddRelease("Bearcat.Release.001");
        var containerAddedUploadConfig = AddUploadConfig(containerAddedRelease, hoster);
        AddUpload(containerAddedUploadConfig, uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(activeImageHoster, containerAddedRelease),
            uploadedAt: new DateTime(2026, 9, 3, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadConfigContainer(
            uploadConfig: containerAddedUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc)
        );

        var imageAddedRelease = AddRelease("Bearcat.Release.002");
        var imageAddedUploadConfig = AddUploadConfig(imageAddedRelease, hoster);
        AddUpload(imageAddedUploadConfig, uploadedAt);
        var imageAddedImageUploadConfig = AddImageUploadConfig(
            activeImageHoster,
            imageAddedRelease
        );
        AddImageUpload(
            imageUploadConfig: imageAddedImageUploadConfig,
            uploadedAt: new DateTime(2026, 9, 6, 10, 0, 0, DateTimeKind.Utc)
        );
        AddImageUpload(
            imageUploadConfig: imageAddedImageUploadConfig,
            uploadedAt: null,
            uploadState: UploadState.Failed
        );
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(inactiveImageHoster, imageAddedRelease),
            uploadedAt: new DateTime(2026, 9, 10, 10, 0, 0, DateTimeKind.Utc)
        );
        AddUploadConfigContainer(
            uploadConfig: imageAddedUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: new DateTime(2026, 9, 8, 10, 0, 0, DateTimeKind.Utc),
            state: LinkCrypterContainerState.CreationFailed
        );
        AddUploadConfigContainer(
            uploadConfig: imageAddedUploadConfig,
            linkCrypterRegistration: inactiveLinkCrypter,
            createdAt: new DateTime(2026, 9, 9, 10, 0, 0, DateTimeKind.Utc)
        );
        var collectionSlotUploadConfig = AddUploadConfig(imageAddedRelease, hoster);
        collectionSlotUploadConfig.CollectionUploadSlot = new CollectionUploadSlot
        {
            ReleaseCollection = AddReleaseCollection("Bearcat.Collection"),
            Key = "forum-a",
            Name = "Forum A",
        };
        AddUploadConfigContainer(
            uploadConfig: collectionSlotUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: new DateTime(2026, 9, 11, 10, 0, 0, DateTimeKind.Utc)
        );

        var allHostersContainerRelease = AddRelease("Bearcat.Release.003");
        var allHostersContainerUploadConfig = AddUploadConfig(allHostersContainerRelease, hoster);
        AddUpload(allHostersContainerUploadConfig, uploadedAt);
        AddReleaseAllHostersContainer(
            uploadConfig: allHostersContainerUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: new DateTime(2026, 9, 7, 10, 0, 0, DateTimeKind.Utc)
        );

        var uploadOnlyRelease = AddRelease("Bearcat.Release.004");
        AddUpload(AddUploadConfig(uploadOnlyRelease, hoster), uploadedAt);

        var requeuedRelease = AddRelease("Bearcat.Release.005");
        AddUpload(AddUploadConfig(requeuedRelease, hoster), uploadedAt);
        requeuedRelease.PostQueueRequeuedAt = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.Release,
            entityIds:
            [
                containerAddedRelease.Id,
                imageAddedRelease.Id,
                allHostersContainerRelease.Id,
                uploadOnlyRelease.Id,
                requeuedRelease.Id,
            ],
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new Dictionary<int, DateTime>
            {
                [containerAddedRelease.Id] = new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc),
                [imageAddedRelease.Id] = new DateTime(2026, 9, 6, 10, 0, 0, DateTimeKind.Utc),
                [allHostersContainerRelease.Id] = new DateTime(
                    2026,
                    9,
                    7,
                    10,
                    0,
                    0,
                    DateTimeKind.Utc
                ),
                [uploadOnlyRelease.Id] = uploadedAt,
                [requeuedRelease.Id] = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc),
            },
            ignoreOrder: true
        );
    }

    [Test]
    public async Task GetLatestPostContentChangeTimesAsync_CollectionWithContainersImageUploadsAndRequeueAfterUpload_ReturnsLatestCountedChangePerCollection()
    {
        // Arrange
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var linkCrypter = CreateLinkCrypterRegistration("Crypter A", isActive: true);
        var imageHoster = CreateImageHosterRegistration("Images A", isActive: true);
        var uploadedAt = new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);

        var containerAddedCollection = AddReleaseCollection("Bearcat.Collection.001");
        var containerAddedSlotUploadConfig = AddCollectionSlotUploadConfig(
            containerAddedCollection,
            hoster
        );
        AddUpload(containerAddedSlotUploadConfig, uploadedAt);
        AddCollectionSlotContainer(
            slotUploadConfig: containerAddedSlotUploadConfig,
            linkCrypterRegistration: linkCrypter,
            createdAt: new DateTime(2026, 9, 4, 10, 0, 0, DateTimeKind.Utc)
        );
        var memberRelease = AddRelease("Bearcat.Collection.001.Member");
        memberRelease.ReleaseCollection = containerAddedCollection;
        AddUploadConfigContainer(
            uploadConfig: AddUploadConfig(memberRelease, hoster),
            linkCrypterRegistration: linkCrypter,
            createdAt: new DateTime(2026, 9, 9, 10, 0, 0, DateTimeKind.Utc)
        );
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(imageHoster, memberRelease),
            uploadedAt: new DateTime(2026, 9, 10, 10, 0, 0, DateTimeKind.Utc)
        );

        var imageAddedCollection = AddReleaseCollection("Bearcat.Collection.002");
        AddUpload(AddCollectionSlotUploadConfig(imageAddedCollection, hoster), uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddCollectionImageUploadConfig(imageHoster, imageAddedCollection),
            uploadedAt: new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc)
        );

        var requeuedCollection = AddReleaseCollection("Bearcat.Collection.003");
        AddUpload(AddCollectionSlotUploadConfig(requeuedCollection, hoster), uploadedAt);
        requeuedCollection.PostQueueRequeuedAt = new DateTime(
            2026,
            9,
            12,
            10,
            0,
            0,
            DateTimeKind.Utc
        );
        await DbContext.SaveChangesAsync();

        // Act
        var result = await repository.GetLatestPostContentChangeTimesAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityIds:
            [
                containerAddedCollection.Id,
                imageAddedCollection.Id,
                requeuedCollection.Id,
            ],
            cancellationToken: CancellationToken.None
        );

        // Assert
        result.ShouldBe(
            new Dictionary<int, DateTime>
            {
                [containerAddedCollection.Id] = new DateTime(
                    2026,
                    9,
                    4,
                    10,
                    0,
                    0,
                    DateTimeKind.Utc
                ),
                [imageAddedCollection.Id] = new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc),
                [requeuedCollection.Id] = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc),
            },
            ignoreOrder: true
        );
    }

    [Test]
    public async Task MarkUploadsPostedAsync_Release_SetsUploadsPostedAtOfReleaseOnly()
    {
        // Arrange
        var release = AddRelease("Bearcat.Release.001");
        var otherRelease = AddRelease("Bearcat.Release.002");
        await DbContext.SaveChangesAsync();

        // Act
        await repository.MarkUploadsPostedAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: release.Id,
            cancellationToken: CancellationToken.None
        );

        // Assert
        DbContext.ChangeTracker.Clear();
        (
            await DbContext.Releases.SingleAsync(candidate => candidate.Id == release.Id)
        ).UploadsPostedAt.ShouldBe(Now);
        (
            await DbContext.Releases.SingleAsync(candidate => candidate.Id == otherRelease.Id)
        ).UploadsPostedAt.ShouldBeNull();
    }

    private ForumPostTemplate AddForumPostTemplate(string name)
    {
        var template = new ForumPostTemplate
        {
            Name = name,
            Type = ForumPostTemplateType.Release,
            TemplateBody = string.Empty,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        DbContext.ForumPostTemplates.Add(template);

        return template;
    }

    private DistributionSiteRegistration AddRegistration(
        string name,
        string className = ForumClassName,
        bool isActive = true,
        bool enableAutomaticPosting = false,
        bool stripDotsForThreadSearch = true
    )
    {
        var registration = new DistributionSiteRegistration
        {
            Name = name,
            DistributionSiteClassName = className,
            SerializedConfig = "{}",
            IsActive = isActive,
            EnableAutomaticPosting = enableAutomaticPosting,
            StripDotsForThreadSearch = stripDotsForThreadSearch,
        };

        DbContext.DistributionSiteRegistrations.Add(registration);

        return registration;
    }

    private ForumPostingRule AddRule(
        DistributionSiteRegistration registration,
        ForumPostTemplate template,
        string name,
        int sortOrder,
        bool isEnabled = true,
        string conditionJson = "{}"
    )
    {
        var rule = new ForumPostingRule
        {
            DistributionSiteRegistration = registration,
            SortOrder = sortOrder,
            Name = name,
            ConditionJson = conditionJson,
            TargetNodeId = "1",
            TargetPathSnapshot = "Forum",
            ForumPostTemplate = template,
            IsEnabled = isEnabled,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        DbContext.ForumPostingRules.Add(rule);

        return rule;
    }

    private Release AddRelease(string name, DateTime? uploadsPostedAt = null)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = $"/tmp/{name}",
            UploadsPostedAt = uploadsPostedAt,
            ReleaseGroup = new ReleaseGroup
            {
                Name = $"{name} group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
        };

        DbContext.Releases.Add(release);

        return release;
    }

    private ReleaseCollection AddReleaseCollection(string name, DateTime? uploadsPostedAt = null)
    {
        var collection = new ReleaseCollection
        {
            ReleaseGroup = new ReleaseGroup
            {
                Name = $"{name} group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
            Key = name.ToLowerInvariant(),
            Name = name,
            CreatedAt = DateTime.UtcNow,
            UploadsPostedAt = uploadsPostedAt,
        };

        DbContext.ReleaseCollections.Add(collection);

        return collection;
    }

    private PostedLocation AddPostedLocation(
        string url,
        Release? release = null,
        ReleaseCollection? collection = null,
        DistributionSiteRegistration? registration = null,
        ForumPostTemplate? template = null,
        DateTime? createdAt = null,
        DateTime? contentUpdatedAt = null
    )
    {
        var postedLocation = new PostedLocation
        {
            Release = release,
            ReleaseCollection = collection,
            DistributionSiteRegistration = registration,
            ForumPostTemplate = template,
            Url = url,
            CreatedAt = createdAt ?? DateTime.UtcNow,
            ContentUpdatedAt = contentUpdatedAt,
        };

        DbContext.PostedLocations.Add(postedLocation);

        return postedLocation;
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

    private UploadConfig AddCollectionSlotUploadConfig(
        ReleaseCollection collection,
        HosterRegistration hosterRegistration
    )
    {
        var memberRelease = AddRelease($"{collection.Name}.E{collection.Releases.Count + 1:00}");
        collection.Releases.Add(memberRelease);

        var uploadConfig = AddUploadConfig(memberRelease, hosterRegistration);
        uploadConfig.CollectionUploadSlot = new CollectionUploadSlot
        {
            ReleaseCollection = collection,
            Key = $"slot-{collection.Releases.Count}",
            Name = $"Slot {collection.Releases.Count}",
        };

        return uploadConfig;
    }

    private void AddUpload(
        UploadConfig uploadConfig,
        DateTime? uploadedAt,
        UploadState uploadState = UploadState.Completed,
        DateTime? createdAt = null
    )
    {
        DbContext.Uploads.Add(
            new Upload
            {
                UploadConfig = uploadConfig,
                HosterRegistration = uploadConfig.HosterRegistration,
                CreatedAt = createdAt ?? uploadedAt ?? DateTime.UtcNow,
                UploadedAt = uploadedAt,
                UploadState = uploadState,
                OnlineState = OnlineState.Online,
            }
        );
    }

    private static LinkCrypterRegistration CreateLinkCrypterRegistration(string name, bool isActive)
    {
        return new LinkCrypterRegistration
        {
            Name = name,
            LinkCrypterClassName = "TestCrypter",
            SerializedConfig = "{}",
            IsActive = isActive,
        };
    }

    private static ImageHosterRegistration CreateImageHosterRegistration(string name, bool isActive)
    {
        return new ImageHosterRegistration
        {
            Name = name,
            ImageHosterClassName = "TestImageHoster",
            SerializedConfig = "{}",
            IsActive = isActive,
        };
    }

    private void AddUploadConfigContainer(
        UploadConfig uploadConfig,
        LinkCrypterRegistration linkCrypterRegistration,
        DateTime createdAt,
        LinkCrypterContainerState state = LinkCrypterContainerState.Created
    )
    {
        DbContext.LinkCrypterContainers.Add(
            new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.Release,
                UploadConfigLinkCrypter = new UploadConfigLinkCrypter
                {
                    UploadConfig = uploadConfig,
                    LinkCrypterRegistration = linkCrypterRegistration,
                },
                LinkCrypterRegistration = linkCrypterRegistration,
                Upload = GetLatestLocalUpload(uploadConfig),
                ContainerUrl = "https://crypter.example/container",
                State = state,
                CreatedAt = createdAt,
            }
        );
    }

    private Upload? GetLatestLocalUpload(UploadConfig uploadConfig)
    {
        return DbContext
            .Uploads.Local.Where(upload => upload.UploadConfig == uploadConfig)
            .OrderByDescending(upload => upload.UploadedAt ?? upload.CreatedAt)
            .FirstOrDefault();
    }

    private ImageUploadConfig AddImageUploadConfig(
        ImageHosterRegistration imageHosterRegistration,
        Release release
    )
    {
        var imageUploadConfig = new ImageUploadConfig
        {
            Release = release,
            ImageHosterRegistration = imageHosterRegistration,
            Name = $"{imageHosterRegistration.Name} images",
        };

        DbContext.ImageUploadConfigs.Add(imageUploadConfig);

        return imageUploadConfig;
    }

    private void AddImageUpload(
        ImageUploadConfig imageUploadConfig,
        DateTime? uploadedAt,
        UploadState uploadState = UploadState.Completed
    )
    {
        DbContext.ImageUploads.Add(
            new ImageUpload
            {
                ImageUploadConfig = imageUploadConfig,
                CreatedAt = uploadedAt ?? DateTime.UtcNow,
                UploadedAt = uploadedAt,
                UploadState = uploadState,
            }
        );
    }

    private void AddReleaseAllHostersContainer(
        UploadConfig uploadConfig,
        LinkCrypterRegistration linkCrypterRegistration,
        DateTime createdAt
    )
    {
        DbContext.UploadConfigLinkCrypters.Add(
            new UploadConfigLinkCrypter
            {
                UploadConfig = uploadConfig,
                LinkCrypterRegistration = linkCrypterRegistration,
                ContainerScope = LinkCrypterContainerScope.ReleaseAllHosters,
            }
        );

        var container = new LinkCrypterContainer
        {
            Scope = LinkCrypterContainerScope.ReleaseAllHosters,
            Release = uploadConfig.Release,
            LinkCrypterRegistration = linkCrypterRegistration,
            ContainerUrl = "https://crypter.example/all-hosters",
            State = LinkCrypterContainerState.Created,
            CreatedAt = createdAt,
        };
        container.SourceUploads.Add(
            new LinkCrypterContainerSourceUpload
            {
                LinkCrypterContainer = container,
                Upload = GetLatestLocalUpload(uploadConfig)!,
            }
        );
        DbContext.LinkCrypterContainers.Add(container);
    }

    private void AddCollectionSlotContainer(
        UploadConfig slotUploadConfig,
        LinkCrypterRegistration linkCrypterRegistration,
        DateTime createdAt,
        LinkCrypterContainerState state = LinkCrypterContainerState.Created
    )
    {
        DbContext.LinkCrypterContainers.Add(
            new LinkCrypterContainer
            {
                Scope = LinkCrypterContainerScope.ReleaseCollection,
                CollectionUploadSlot = slotUploadConfig.CollectionUploadSlot,
                LinkCrypterRegistration = linkCrypterRegistration,
                ContainerUrl = "https://crypter.example/collection",
                State = state,
                CreatedAt = createdAt,
            }
        );
    }

    private ImageUploadConfig AddCollectionImageUploadConfig(
        ImageHosterRegistration imageHosterRegistration,
        ReleaseCollection collection
    )
    {
        var imageUploadConfig = new ImageUploadConfig
        {
            ReleaseCollection = collection,
            ImageHosterRegistration = imageHosterRegistration,
            Name = $"{imageHosterRegistration.Name} collection images",
        };

        DbContext.ImageUploadConfigs.Add(imageUploadConfig);

        return imageUploadConfig;
    }

    private List<Release> AddPostedReleasesWithContentChangesOfEverySource()
    {
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var activeLinkCrypter = CreateLinkCrypterRegistration("Crypter A", isActive: true);
        var inactiveLinkCrypter = CreateLinkCrypterRegistration("Crypter B", isActive: false);
        var activeImageHoster = CreateImageHosterRegistration("Images A", isActive: true);
        var inactiveImageHoster = CreateImageHosterRegistration("Images B", isActive: false);
        var uploadedAt = new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);
        var changedBeforePostAt = new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc);
        var postedAt = new DateTime(2026, 9, 10, 10, 0, 0, DateTimeKind.Utc);
        var changedAfterPostAt = new DateTime(2026, 9, 10, 10, 0, 0, 1, DateTimeKind.Utc);

        var reuploadedRelease = AddRelease("Bearcat.Release.001", uploadsPostedAt: postedAt);
        var reuploadedUploadConfig = AddUploadConfig(reuploadedRelease, hoster);
        AddUpload(reuploadedUploadConfig, uploadedAt);
        AddUpload(reuploadedUploadConfig, changedAfterPostAt);

        var containerAddedRelease = AddRelease("Bearcat.Release.002", uploadsPostedAt: postedAt);
        var containerAddedUploadConfig = AddUploadConfig(containerAddedRelease, hoster);
        AddUpload(containerAddedUploadConfig, uploadedAt);
        AddUploadConfigContainer(
            uploadConfig: containerAddedUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedAfterPostAt
        );

        var allHostersContainerAddedRelease = AddRelease(
            "Bearcat.Release.003",
            uploadsPostedAt: postedAt
        );
        var allHostersContainerAddedUploadConfig = AddUploadConfig(
            allHostersContainerAddedRelease,
            hoster
        );
        AddUpload(allHostersContainerAddedUploadConfig, uploadedAt);
        AddReleaseAllHostersContainer(
            uploadConfig: allHostersContainerAddedUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedAfterPostAt
        );

        var imageAddedRelease = AddRelease("Bearcat.Release.004", uploadsPostedAt: postedAt);
        AddUpload(AddUploadConfig(imageAddedRelease, hoster), uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(activeImageHoster, imageAddedRelease),
            uploadedAt: changedAfterPostAt
        );

        var requeuedRelease = AddRelease("Bearcat.Release.005", uploadsPostedAt: postedAt);
        AddUpload(AddUploadConfig(requeuedRelease, hoster), uploadedAt);
        requeuedRelease.PostQueueRequeuedAt = changedAfterPostAt;

        var allSourcesOlderRelease = AddRelease("Bearcat.Release.006", uploadsPostedAt: postedAt);
        var allSourcesOlderUploadConfig = AddUploadConfig(allSourcesOlderRelease, hoster);
        AddUpload(allSourcesOlderUploadConfig, uploadedAt);
        AddUploadConfigContainer(
            uploadConfig: allSourcesOlderUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedBeforePostAt
        );
        var allSourcesOlderMirrorUploadConfig = AddUploadConfig(allSourcesOlderRelease, hoster);
        AddUpload(allSourcesOlderMirrorUploadConfig, uploadedAt);
        AddReleaseAllHostersContainer(
            uploadConfig: allSourcesOlderMirrorUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedBeforePostAt
        );
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(activeImageHoster, allSourcesOlderRelease),
            uploadedAt: changedBeforePostAt
        );
        allSourcesOlderRelease.PostQueueRequeuedAt = changedBeforePostAt;

        var inactiveLinkCrypterRelease = AddRelease(
            "Bearcat.Release.007",
            uploadsPostedAt: postedAt
        );
        var inactiveLinkCrypterUploadConfig = AddUploadConfig(inactiveLinkCrypterRelease, hoster);
        AddUpload(inactiveLinkCrypterUploadConfig, uploadedAt);
        AddUploadConfigContainer(
            uploadConfig: inactiveLinkCrypterUploadConfig,
            linkCrypterRegistration: inactiveLinkCrypter,
            createdAt: changedAfterPostAt
        );

        var failedContainerRelease = AddRelease("Bearcat.Release.008", uploadsPostedAt: postedAt);
        var failedContainerUploadConfig = AddUploadConfig(failedContainerRelease, hoster);
        AddUpload(failedContainerUploadConfig, uploadedAt);
        AddUploadConfigContainer(
            uploadConfig: failedContainerUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedAfterPostAt,
            state: LinkCrypterContainerState.CreationFailed
        );

        var inactiveImageHosterRelease = AddRelease(
            "Bearcat.Release.009",
            uploadsPostedAt: postedAt
        );
        AddUpload(AddUploadConfig(inactiveImageHosterRelease, hoster), uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddImageUploadConfig(
                inactiveImageHoster,
                inactiveImageHosterRelease
            ),
            uploadedAt: changedAfterPostAt
        );

        return
        [
            reuploadedRelease,
            containerAddedRelease,
            allHostersContainerAddedRelease,
            imageAddedRelease,
            requeuedRelease,
        ];
    }

    private List<ReleaseCollection> AddPostedReleaseCollectionsWithContentChangesOfEverySource()
    {
        var hoster = CreateHosterRegistration("Alpha", isActive: true);
        var activeLinkCrypter = CreateLinkCrypterRegistration("Crypter A", isActive: true);
        var inactiveLinkCrypter = CreateLinkCrypterRegistration("Crypter B", isActive: false);
        var activeImageHoster = CreateImageHosterRegistration("Images A", isActive: true);
        var inactiveImageHoster = CreateImageHosterRegistration("Images B", isActive: false);
        var uploadedAt = new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);
        var changedBeforePostAt = new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc);
        var postedAt = new DateTime(2026, 9, 10, 10, 0, 0, DateTimeKind.Utc);
        var changedAfterPostAt = new DateTime(2026, 9, 10, 10, 0, 0, 1, DateTimeKind.Utc);

        var reuploadedCollection = AddReleaseCollection(
            "Bearcat.Collection.001",
            uploadsPostedAt: postedAt
        );
        var reuploadedSlotUploadConfig = AddCollectionSlotUploadConfig(
            reuploadedCollection,
            hoster
        );
        AddUpload(reuploadedSlotUploadConfig, uploadedAt);
        AddUpload(reuploadedSlotUploadConfig, changedAfterPostAt);

        var containerAddedCollection = AddReleaseCollection(
            "Bearcat.Collection.002",
            uploadsPostedAt: postedAt
        );
        var containerAddedSlotUploadConfig = AddCollectionSlotUploadConfig(
            containerAddedCollection,
            hoster
        );
        AddUpload(containerAddedSlotUploadConfig, uploadedAt);
        AddCollectionSlotContainer(
            slotUploadConfig: containerAddedSlotUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedAfterPostAt
        );

        var imageAddedCollection = AddReleaseCollection(
            "Bearcat.Collection.003",
            uploadsPostedAt: postedAt
        );
        AddUpload(AddCollectionSlotUploadConfig(imageAddedCollection, hoster), uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddCollectionImageUploadConfig(
                activeImageHoster,
                imageAddedCollection
            ),
            uploadedAt: changedAfterPostAt
        );

        var requeuedCollection = AddReleaseCollection(
            "Bearcat.Collection.004",
            uploadsPostedAt: postedAt
        );
        AddUpload(AddCollectionSlotUploadConfig(requeuedCollection, hoster), uploadedAt);
        requeuedCollection.PostQueueRequeuedAt = changedAfterPostAt;

        var allSourcesOlderCollection = AddReleaseCollection(
            "Bearcat.Collection.005",
            uploadsPostedAt: postedAt
        );
        var allSourcesOlderSlotUploadConfig = AddCollectionSlotUploadConfig(
            allSourcesOlderCollection,
            hoster
        );
        AddUpload(allSourcesOlderSlotUploadConfig, uploadedAt);
        AddCollectionSlotContainer(
            slotUploadConfig: allSourcesOlderSlotUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedBeforePostAt
        );
        AddImageUpload(
            imageUploadConfig: AddCollectionImageUploadConfig(
                activeImageHoster,
                allSourcesOlderCollection
            ),
            uploadedAt: changedBeforePostAt
        );
        allSourcesOlderCollection.PostQueueRequeuedAt = changedBeforePostAt;

        var inactiveLinkCrypterCollection = AddReleaseCollection(
            "Bearcat.Collection.006",
            uploadsPostedAt: postedAt
        );
        var inactiveLinkCrypterSlotUploadConfig = AddCollectionSlotUploadConfig(
            inactiveLinkCrypterCollection,
            hoster
        );
        AddUpload(inactiveLinkCrypterSlotUploadConfig, uploadedAt);
        AddCollectionSlotContainer(
            slotUploadConfig: inactiveLinkCrypterSlotUploadConfig,
            linkCrypterRegistration: inactiveLinkCrypter,
            createdAt: changedAfterPostAt
        );

        var failedContainerCollection = AddReleaseCollection(
            "Bearcat.Collection.007",
            uploadsPostedAt: postedAt
        );
        var failedContainerSlotUploadConfig = AddCollectionSlotUploadConfig(
            failedContainerCollection,
            hoster
        );
        AddUpload(failedContainerSlotUploadConfig, uploadedAt);
        AddCollectionSlotContainer(
            slotUploadConfig: failedContainerSlotUploadConfig,
            linkCrypterRegistration: activeLinkCrypter,
            createdAt: changedAfterPostAt,
            state: LinkCrypterContainerState.CreationFailed
        );

        var inactiveImageHosterCollection = AddReleaseCollection(
            "Bearcat.Collection.008",
            uploadsPostedAt: postedAt
        );
        AddUpload(AddCollectionSlotUploadConfig(inactiveImageHosterCollection, hoster), uploadedAt);
        AddImageUpload(
            imageUploadConfig: AddCollectionImageUploadConfig(
                inactiveImageHoster,
                inactiveImageHosterCollection
            ),
            uploadedAt: changedAfterPostAt
        );

        return
        [
            reuploadedCollection,
            containerAddedCollection,
            imageAddedCollection,
            requeuedCollection,
        ];
    }
}
