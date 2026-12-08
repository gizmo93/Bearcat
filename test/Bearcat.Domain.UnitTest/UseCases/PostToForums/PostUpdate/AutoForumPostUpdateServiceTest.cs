using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.PostUpdate;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Moq;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums.PostUpdate;

public class AutoForumPostUpdateServiceTest
{
    [Test]
    public async Task UpdatePostOnSiteAsync_StoredTemplate_RendersTheStoredTemplateAndEditsThePost()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        var renderer = new FakeForumPostContentRenderer();
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter, renderer);

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        renderer.RenderedTemplateIds.ShouldBe([3]);

        var edited = submitter.EditedPosts.ShouldHaveSingleItem();
        edited.RegistrationId.ShouldBe(5);
        edited.PostedUrl.ShouldBe("https://forum.test/threads/1");
        edited.Body.ShouldBe(renderer.Content);
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_WithoutStoredTemplate_UsesTheCurrentRuleMatch()
    {
        // Arrange
        var repository = CreateOutdatedRepository();
        var renderer = new FakeForumPostContentRenderer();
        var service = CreateService(repository, new FakeForumPostSubmitter(), renderer);

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        renderer.RenderedTemplateIds.ShouldBe([7]);
    }

    [Test]
    public async Task UpdatePostedLocationAsync_TemplateOverride_TakesPrecedenceOverTheStoredTemplate()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        repository.UpdateTargets.Add(
            new AutoPostUpdateTarget(
                PostedLocationId: 9,
                EntityType: ForumPostTemplateType.Release,
                EntityId: 1,
                EntityName: AutoPostTestFactory.ReleaseName,
                DistributionSiteRegistrationId: 5,
                DistributionSiteRegistrationName: "Board",
                PostedUrl: "https://forum.test/threads/1",
                ForumPostTemplateId: 3
            )
        );
        var renderer = new FakeForumPostContentRenderer();
        var service = CreateService(repository, new FakeForumPostSubmitter(), renderer);

        // Act
        var result = await service.UpdatePostedLocationAsync(
            postedLocationId: 9,
            forumPostTemplateIdOverride: 11
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        renderer.RenderedTemplateIds.ShouldBe([11]);
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_NoTemplateResolvable_Fails()
    {
        // Arrange
        var repository = CreateOutdatedRepository(
            registration: AutoPostTestFactory.CreateRegistration(
                id: 5,
                name: "Board",
                rules: AutoPostTestFactory.CreateRule(resolutions: ["R2160p"])
            )
        );
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Failed);
        result.Errors.ShouldHaveSingleItem();
        submitter.EditedPosts.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_SuccessfulEdit_StoresTheNormalizedUrlAndTheTemplate()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        var submitter = new FakeForumPostSubmitter
        {
            EditedPostUrl = "https://forum.test/threads/name.42/post-1234",
        };
        var service = CreateService(repository, submitter);

        // Act
        await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        var updated = repository.UpdatedPostedLocations.ShouldHaveSingleItem();
        updated.PostedLocationId.ShouldBe(9);
        updated.Url.ShouldBe("https://forum.test/threads/name.42/post-1234");
        updated.ForumPostTemplateId.ShouldBe(3);
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_FailingEdit_CreatesNoNotification()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        var submitter = new FakeForumPostSubmitter { FailingRegistrationIds = [5] };
        var notificationService = new FakeNotificationService();
        var service = CreateService(
            repository,
            submitter,
            notificationService: notificationService
        );

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Failed);
        repository.UpdatedPostedLocations.ShouldBeEmpty();
        notificationService.Created.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_SubmitterThrowsAfterCancellation_PropagatesTheCancellation()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        var submitter = new FakeForumPostSubmitter
        {
            ThrowOnSubmit = new OperationCanceledException(),
        };
        var service = CreateService(repository, submitter);
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        // Act
        var updatePost = () =>
            service.UpdatePostOnSiteAsync(
                entityType: ForumPostTemplateType.Release,
                entityId: 1,
                distributionSiteRegistrationId: 5,
                cancellationToken: cancellationTokenSource.Token
            );

        // Assert
        await updatePost.ShouldThrowAsync<OperationCanceledException>();
        repository.UpdatedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_SiteWithoutPostedLocation_IsSkipped()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
        };
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.NotPosted);
        submitter.EditedPosts.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_BlockedRelease_IsSkipped()
    {
        // Arrange
        var repository = CreateOutdatedRepository(
            forumPostTemplateId: 3,
            release: AutoPostTestFactory.CreateRelease(qualityGateState: QualityGateState.Failed)
        );
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.Blocked);
        result.BlockedReason.ShouldBe(AutoPostBlockedReason.QualityGateNotPassed);
    }

    [Test]
    public async Task UpdatePostedLocationAsync_CollectionPostWithoutOtherPendingSites_EditsThePostAndMarksTheCollectionPosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections = [AutoPostTestFactory.CreateReleaseCollection(id: 4)],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            UpdateTargets =
            [
                new AutoPostUpdateTarget(
                    PostedLocationId: 9,
                    EntityType: ForumPostTemplateType.ReleaseCollection,
                    EntityId: 4,
                    EntityName: AutoPostTestFactory.ReleaseCollectionName,
                    DistributionSiteRegistrationId: 5,
                    DistributionSiteRegistrationName: "Board",
                    PostedUrl: "https://forum.test/threads/1",
                    ForumPostTemplateId: null
                ),
            ],
            ReleaseCollectionPostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(postedLocationId: 9, entityId: 4),
            ],
        };
        var renderer = new FakeForumPostContentRenderer();
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter, renderer);

        // Act
        var result = await service.UpdatePostedLocationAsync(
            postedLocationId: 9,
            forumPostTemplateIdOverride: 12
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        renderer.RenderedTemplateIds.ShouldBe([12]);
        submitter
            .EditedPosts.ShouldHaveSingleItem()
            .PostedUrl.ShouldBe("https://forum.test/threads/1");
        repository.UpdatedPostedLocations.ShouldHaveSingleItem().ForumPostTemplateId.ShouldBe(12);
        result.UploadsMarkedPosted.ShouldBeTrue();
        repository.MarkedReleaseCollectionIds.ShouldBe([4]);
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_LastStaleSite_MarksTheReleasePosted()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.UploadsMarkedPosted.ShouldBeTrue();
        repository.MarkedReleaseIds.ShouldBe([1]);
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_AnotherStaleSiteRemains_DoesNotMarkTheReleasePosted()
    {
        // Arrange
        var repository = CreateOutdatedRepository(forumPostTemplateId: 3);
        repository.Registrations.Add(AutoPostTestFactory.CreateRegistration(id: 6, name: "Other"));
        repository.PostedLocations.Add(
            AutoPostTestFactory.CreatePostedLocation(
                postedLocationId: 10,
                distributionSiteRegistrationId: 6,
                forumPostTemplateId: 3
            )
        );
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        result.UploadsMarkedPosted.ShouldBeFalse();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task UpdatePostOnSiteAsync_OutdatedCollectionPost_EditsTheExistingPostAndMarksTheCollectionPosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections = [AutoPostTestFactory.CreateReleaseCollection(id: 4)],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Board",
                    rules: AutoPostTestFactory.CreateRule(
                        forumPostTemplateId: 8,
                        templateType: ForumPostTemplateType.ReleaseCollection
                    )
                ),
            ],
            ReleaseCollectionPostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(postedLocationId: 9, entityId: 4),
            ],
            ReleaseCollectionLatestPostContentChangeTimes =
            {
                [4] = AutoPostTestFactory.ReuploadedAt,
            },
            Now = AutoPostTestFactory.ReuploadedAt.AddHours(1),
        };
        var renderer = new FakeForumPostContentRenderer();
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter, renderer);

        // Act
        var result = await service.UpdatePostOnSiteAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityId: 4,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Updated);
        renderer.RenderedTemplateIds.ShouldBe([8]);
        submitter
            .EditedPosts.ShouldHaveSingleItem()
            .PostedUrl.ShouldBe("https://forum.test/threads/1");
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();
        repository.UpdatedPostedLocations.ShouldHaveSingleItem().PostedLocationId.ShouldBe(9);
        repository.MarkedReleaseCollectionIds.ShouldBe([4]);
    }

    private static FakeAutoForumPostingRepository CreateOutdatedRepository(
        int? forumPostTemplateId = null,
        Release? release = null,
        AutoPostRegistration? registration = null
    )
    {
        return new FakeAutoForumPostingRepository
        {
            Releases = [release ?? AutoPostTestFactory.CreateRelease()],
            Registrations = [registration ?? AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: forumPostTemplateId
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
    }

    private static AutoForumPostUpdateService CreateService(
        FakeAutoForumPostingRepository repository,
        FakeForumPostSubmitter submitter,
        FakeForumPostContentRenderer? contentRenderer = null,
        FakeNotificationService? notificationService = null
    )
    {
        var planService = new AutoForumPostingPlanService(repository);

        return new AutoForumPostUpdateService(
            planService: planService,
            repository: repository,
            contentRenderer: contentRenderer ?? new FakeForumPostContentRenderer(),
            submitter: submitter,
            notificationService: notificationService ?? new FakeNotificationService(),
            uploadsPostedStatusService: new UploadsPostedStatusService(planService, repository),
            activityRepository: new Mock<IForumPostingActivityRepository>().Object
        );
    }
}
