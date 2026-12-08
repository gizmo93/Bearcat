using Bearcat.Abstractions.Configurations;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Configurations;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.Shared.ForumPosting;
using Bearcat.Domain.Shared.ForumPostRendering;
using Bearcat.Domain.UseCases.PostToForums;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.PostCreation;
using Bearcat.Domain.UseCases.PostToForums.PostUpdate;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public class AutoForumPostingRunnerTest
{
    private static readonly DateTime Now = new(2026, 9, 16, 12, 0, 0, DateTimeKind.Unspecified);

    [Test]
    public async Task RunAsync_MixedRegistrations_PostsOnlyToAutomaticallyEnabledSites()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "Automatic"),
                AutoPostTestFactory.CreateRegistration(
                    id: 6,
                    name: "Manual",
                    AutoPostTestFactory.CreateRule()
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(1);
        result.FailedCount.ShouldBe(0);
        submitter.NewThreads.ShouldHaveSingleItem().RegistrationId.ShouldBe(5);
        repository
            .RecordedPostedLocations.ShouldHaveSingleItem()
            .DistributionSiteRegistrationId.ShouldBe(5);
    }

    [Test]
    public async Task RunAsync_PostedToAutomaticSite_RecordsPostedActivityOfBackgroundTask()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
        };
        var submitter = new FakeForumPostSubmitter();
        var activityRepository = new Mock<IForumPostingActivityRepository>();
        var runner = CreateRunner(
            repository: repository,
            submitter: submitter,
            activityRepository: activityRepository
        );

        // Act
        await runner.RunAsync();

        // Assert
        activityRepository.Verify(
            activities =>
                activities.AddAsync(
                    ForumPostTemplateType.Release,
                    1,
                    AutoPostTestFactory.ReleaseName,
                    5,
                    "Automatic",
                    ForumPostingActivityKind.Posted,
                    ForumPostingActivityTrigger.BackgroundTask,
                    submitter.NewThreadUrl,
                    "Rule 1",
                    "Board › Movies › HD",
                    null,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task RunAsync_FailingSubmit_RecordsPostFailedActivityWithTheError()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Broken")],
        };
        var submitter = new FakeForumPostSubmitter { FailingRegistrationIds = [5] };
        var activityRepository = new Mock<IForumPostingActivityRepository>();
        var runner = CreateRunner(
            repository: repository,
            submitter: submitter,
            activityRepository: activityRepository
        );

        // Act
        await runner.RunAsync();

        // Assert
        activityRepository.Verify(
            activities =>
                activities.AddAsync(
                    ForumPostTemplateType.Release,
                    1,
                    AutoPostTestFactory.ReleaseName,
                    5,
                    "Broken",
                    ForumPostingActivityKind.PostFailed,
                    ForumPostingActivityTrigger.BackgroundTask,
                    null,
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    "Submit to 5 failed",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task RunAsync_BlockedRelease_PostsNothing()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(qualityGateState: QualityGateState.Failed),
            ],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        result.Failures.ShouldBeEmpty();
        submitter.NewThreads.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_OneFailingSite_KeepsPostingToTheRemainingSites()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "Broken"),
                CreateAutomaticRegistration(id: 6, name: "Working"),
            ],
        };
        var submitter = new FakeForumPostSubmitter { FailingRegistrationIds = [5] };
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(1);
        result.FailedCount.ShouldBe(1);
        submitter.NewThreads.ShouldHaveSingleItem().RegistrationId.ShouldBe(6);

        var failure = result.Failures.ShouldHaveSingleItem();
        failure.EntityType.ShouldBe(ForumPostTemplateType.Release);
        failure.EntityId.ShouldBe(1);
        failure.EntityName.ShouldBe(AutoPostTestFactory.ReleaseName);
        failure.DistributionSiteRegistrationId.ShouldBe(5);
        failure.DistributionSiteRegistrationName.ShouldBe("Broken");
        failure.Messages.ShouldBe(["Submit to 5 failed"]);
    }

    [Test]
    public async Task RunAsync_MoreQueuedReleasesThanOneBatch_PlansReleasesInBatchesOfFiveHundred()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = Enumerable
                .Range(1, 1001)
                .Select(id =>
                    AutoPostTestFactory.CreateRelease(
                        id: id,
                        qualityGateState: QualityGateState.Failed
                    )
                )
                .ToList(),
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
        };
        var runner = CreateRunner(repository, new FakeForumPostSubmitter());

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        repository.PlanningRoundCount.ShouldBe(3);
    }

    [Test]
    public async Task RunAsync_StalePostOnAnAutomaticSite_UpdatesItAndMarksTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
            Now = AutoPostTestFactory.ReuploadedAt.AddHours(1),
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.UpdatedCount.ShouldBe(1);
        result.PostedCount.ShouldBe(0);
        result.FailedCount.ShouldBe(0);
        submitter.EditedPosts.ShouldHaveSingleItem().RegistrationId.ShouldBe(5);
        repository.UpdatedPostedLocations.ShouldHaveSingleItem().PostedLocationId.ShouldBe(9);
        repository.MarkedReleaseIds.ShouldBe([1]);
    }

    [Test]
    public async Task RunAsync_StalePostOnAnAutomaticSiteWithoutPostUpdates_UpdatesNothingAndMarksTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "Automatic") with
                {
                    EnableAutomaticPostUpdates = false,
                },
            ],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
            Now = AutoPostTestFactory.ReuploadedAt.AddHours(1),
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.UpdatedCount.ShouldBe(0);
        submitter.EditedPosts.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBe([1]);
    }

    [Test]
    public async Task RunAsync_StalePostOnAManualSiteWithoutPostUpdates_KeepsTheReleaseQueued()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(id: 5, name: "Manual") with
                {
                    EnableAutomaticPostUpdates = false,
                },
            ],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        await runner.RunAsync();

        // Assert
        submitter.EditedPosts.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_StalePostOnAManualSite_UpdatesNothingAndKeepsTheReleaseQueued()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5, name: "Manual")],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.UpdatedCount.ShouldBe(0);
        submitter.EditedPosts.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_FailingUpdate_ReportsAFailureAndKeepsTheReleaseInTheQueue()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var submitter = new FakeForumPostSubmitter { FailingRegistrationIds = [5] };
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.UpdatedCount.ShouldBe(0);
        result.Failures.ShouldHaveSingleItem().DistributionSiteRegistrationId.ShouldBe(5);
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_NoRuleMatchesAnywhere_DoesNotMarkTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease(resolution: ReleaseResolution.R720p)],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        result.UpdatedCount.ShouldBe(0);
        submitter.NewThreads.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_StaleAutomaticSiteAndStaleManualSite_DoesNotMarkTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "Automatic"),
                AutoPostTestFactory.CreateRegistration(id: 6, name: "Manual"),
            ],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 10,
                    distributionSiteRegistrationId: 6,
                    forumPostTemplateId: 3
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
            Now = AutoPostTestFactory.ReuploadedAt.AddHours(1),
        };
        var runner = CreateRunner(repository, new FakeForumPostSubmitter());

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.UpdatedCount.ShouldBe(1);
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_OnlySiteAlreadyPostedAndCurrent_MarksTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        result.UpdatedCount.ShouldBe(0);
        submitter.NewThreads.ShouldBeEmpty();
        submitter.EditedPosts.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBe([1]);
    }

    [Test]
    public async Task RunAsync_AlreadyPostedSiteAndPendingManualSite_DoesNotMarkTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "Automatic"),
                AutoPostTestFactory.CreateRegistration(id: 6, name: "Manual"),
            ],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        submitter.NewThreads.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task RunAsync_QueuedReleaseAndCollection_PostsBothWithTheirOwnRules()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease(id: 1)],
            ReleaseCollections = [AutoPostTestFactory.CreateReleaseCollection(id: 4)],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Automatic",
                    rules:
                    [
                        AutoPostTestFactory.CreateRule(id: 1, forumPostTemplateId: 7),
                        AutoPostTestFactory.CreateRule(
                            id: 2,
                            forumPostTemplateId: 8,
                            templateType: ForumPostTemplateType.ReleaseCollection
                        ),
                    ]
                ) with
                {
                    EnableAutomaticPosting = true,
                },
            ],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(2);
        result.FailedCount.ShouldBe(0);
        submitter
            .NewThreads.Select(thread => thread.Title)
            .ShouldBe(["Some Movie 2021 1080p BluRay - GROUP", "Some Show S01 1080p WEB - GROUP"]);
        repository.PostedLocations.ShouldHaveSingleItem().ForumPostTemplateId.ShouldBe(7);
        repository
            .ReleaseCollectionPostedLocations.ShouldHaveSingleItem()
            .ForumPostTemplateId.ShouldBe(8);
        repository.MarkedReleaseIds.ShouldBe([1]);
        repository.MarkedReleaseCollectionIds.ShouldBe([4]);
    }

    [Test]
    public async Task RunAsync_SiteWithRetryScheduledInTheFuture_SkipsTheSite()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
            ForumPostingFailures =
            [
                CreateRetryScheduledFailure(
                    failedAttemptCount: 1,
                    nextAttemptAt: Now.AddMinutes(10)
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter();
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        result.Failures.ShouldBeEmpty();
        submitter.NewThreads.ShouldBeEmpty();
        repository.ForumPostingFailures.ShouldHaveSingleItem().FailedAttemptCount.ShouldBe(1);
    }

    [Test]
    public async Task RunAsync_FifthFailedAttempt_GivesUpWithOneNotification()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Broken")],
            ForumPostingFailures =
            [
                CreateRetryScheduledFailure(
                    failedAttemptCount: 4,
                    nextAttemptAt: Now.AddMinutes(-1)
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter { FailingRegistrationIds = [5] };
        var notificationService = new FakeNotificationService();
        var runner = CreateRunner(repository, submitter, notificationService);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.FailedCount.ShouldBe(1);

        var failure = repository.ForumPostingFailures.ShouldHaveSingleItem();
        failure.State.ShouldBe(ForumPostingFailureState.GaveUp);
        failure.FailedAttemptCount.ShouldBe(5);
        failure.NextAttemptAt.ShouldBeNull();
        failure.LastErrorMessage.ShouldBe("Submit to 5 failed");

        var notification = notificationService.Created.ShouldHaveSingleItem();
        notification.Kind.ShouldBe(NotificationKind.AutomaticForumPostFailed);
        notification.Message.ShouldContain("5 failed attempts");
    }

    [Test]
    public async Task RunAsync_SeveralMatchingThreads_WaitsForThreadSelectionWithOneNotification()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(
                    id: 5,
                    name: "Board",
                    rule: AutoPostTestFactory.CreateRule(
                        postMode: ForumPostPostMode.ReplyToExistingElseNewThread
                    )
                ),
            ],
        };
        var submitter = new FakeForumPostSubmitter
        {
            ExistingThreads =
            [
                new ExistingThread(
                    "Some Movie 2021 1080p BluRay GROUP PROPER",
                    "https://forum.test/threads/1"
                ),
                new ExistingThread(
                    "Some Movie 2021 1080p BluRay GROUP REPACK",
                    "https://forum.test/threads/2"
                ),
            ],
        };
        var notificationService = new FakeNotificationService();
        var runner = CreateRunner(repository, submitter, notificationService);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(0);
        result.Failures.ShouldBeEmpty();
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();

        var failure = repository.ForumPostingFailures.ShouldHaveSingleItem();
        failure.State.ShouldBe(ForumPostingFailureState.WaitingForThreadSelection);
        failure.FailedAttemptCount.ShouldBe(0);
        failure.NextAttemptAt.ShouldBeNull();
        failure.LastErrorMessage.ShouldBe(
            "Several matching threads found: Some Movie 2021 1080p BluRay GROUP PROPER | Some Movie 2021 1080p BluRay GROUP REPACK"
        );

        notificationService
            .Created.ShouldHaveSingleItem()
            .Kind.ShouldBe(NotificationKind.AutomaticForumPostFailed);
    }

    [Test]
    public async Task RunAsync_TwoAutomaticRegistrations_SubmitsToBothSitesConcurrently()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "First"),
                CreateAutomaticRegistration(id: 6, name: "Second"),
            ],
        };
        var submitter = new FakeForumPostSubmitter
        {
            RegistrationIdsToAwaitBeforeCompletingSubmit = { [5] = 6 },
        };
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.Failures.ShouldBeEmpty();
        result.PostedCount.ShouldBe(2);
        submitter
            .NewThreads.Select(thread => thread.RegistrationId)
            .ShouldBe([5, 6], ignoreOrder: true);
    }

    [Test]
    public async Task RunAsync_SeveralReleasesForOneRegistration_NeverSubmitsToItConcurrently()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(id: 1),
                AutoPostTestFactory.CreateRelease(id: 2),
                AutoPostTestFactory.CreateRelease(id: 3),
            ],
            Registrations = [CreateAutomaticRegistration(id: 5, name: "Automatic")],
        };
        var submitter = new FakeForumPostSubmitter
        {
            SubmitDuration = TimeSpan.FromMilliseconds(20),
        };
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(3);
        submitter.MaximumConcurrentSubmitCountsByRegistrationId[5].ShouldBe(1);
    }

    [Test]
    public async Task RunAsync_LastTwoOpenSitesPostedConcurrently_MarksTheReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                CreateAutomaticRegistration(id: 5, name: "First"),
                CreateAutomaticRegistration(id: 6, name: "Second"),
            ],
        };
        var submitter = new FakeForumPostSubmitter
        {
            RegistrationIdsToAwaitBeforeCompletingSubmit = { [5] = 6, [6] = 5 },
        };
        var runner = CreateRunner(repository, submitter);

        // Act
        var result = await runner.RunAsync();

        // Assert
        result.PostedCount.ShouldBe(2);
        repository.MarkedReleaseIds.ShouldContain(1);
    }

    private static ForumPostingFailure CreateRetryScheduledFailure(
        int failedAttemptCount,
        DateTime nextAttemptAt
    )
    {
        return new ForumPostingFailure
        {
            ReleaseId = 1,
            DistributionSiteRegistrationId = 5,
            FailedAttemptCount = failedAttemptCount,
            NextAttemptAt = nextAttemptAt,
            LastErrorMessage = "Submit to 5 failed",
            State = ForumPostingFailureState.RetryScheduled,
        };
    }

    private static AutoPostRegistration CreateAutomaticRegistration(
        int id,
        string name,
        ForumPostingRule? rule = null
    )
    {
        return AutoPostTestFactory.CreateRegistration(
            id,
            name,
            rule ?? AutoPostTestFactory.CreateRule()
        ) with
        {
            EnableAutomaticPosting = true,
        };
    }

    private static AutoForumPostingRunner CreateRunner(
        FakeAutoForumPostingRepository repository,
        FakeForumPostSubmitter submitter,
        FakeNotificationService? notificationService = null,
        Mock<IForumPostingActivityRepository>? activityRepository = null
    )
    {
        var configurationProvider = new Mock<IApplicationConfigurationProvider>();

        configurationProvider
            .Setup(provider => provider.GetConfiguration<AutoForumPostingConfiguration>())
            .Returns(new AutoForumPostingConfiguration());

        var timeProvider = new Mock<TimeProvider>(new ConfigurationBuilder().Build());
        timeProvider.Setup(provider => provider.GetLocalNow()).Returns(Now);

        var services = new ServiceCollection();
        services.AddSingleton<IAutoForumPostingRepository>(repository);
        services.AddSingleton(
            (activityRepository ?? new Mock<IForumPostingActivityRepository>()).Object
        );
        services.AddSingleton<IForumPostSubmitter>(submitter);
        services.AddSingleton<IForumPostContentRenderer>(new FakeForumPostContentRenderer());
        services.AddSingleton<INotificationService>(
            notificationService ?? new FakeNotificationService()
        );
        services.AddSingleton(timeProvider.Object);
        services.AddSingleton(configurationProvider.Object);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<AutoForumPostingPlanService>();
        services.AddScoped<UploadsPostedStatusService>();
        services.AddScoped<AutoForumPostCreationService>();
        services.AddScoped<AutoForumPostUpdateService>();
        services.AddScoped<AutoForumPostingRunner>();

        return services
            .BuildServiceProvider()
            .CreateScope()
            .ServiceProvider.GetRequiredService<AutoForumPostingRunner>();
    }
}
