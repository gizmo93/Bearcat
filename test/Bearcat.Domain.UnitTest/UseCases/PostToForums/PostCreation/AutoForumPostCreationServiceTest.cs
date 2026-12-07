using Bearcat.Abstractions.DistributionSite;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.PostCreation;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums.PostCreation;

public class AutoForumPostCreationServiceTest
{
    [Test]
    public async Task CreatePostOnSiteAsync_ReplyModeWithOneMatchingThread_RepliesToMatchingThread()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(postMode: ForumPostPostMode.ReplyToExistingElseNewThread)
        );
        var submitter = new FakeForumPostSubmitter
        {
            ExistingThreads =
            [
                new ExistingThread("Other Movie 2020 720p", "https://forum.test/threads/other"),
                new ExistingThread(
                    "Some Movie 2021 1080p BluRay GROUP",
                    "https://forum.test/threads/matching"
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.PostedUrl.ShouldBe(submitter.ReplyUrl);
        submitter.NewThreads.ShouldBeEmpty();
        submitter
            .SearchedReleaseNames.ShouldHaveSingleItem()
            .ShouldBe("Some Movie 2021 1080p BluRay - GROUP");

        var reply = submitter.Replies.ShouldHaveSingleItem();
        reply.RegistrationId.ShouldBe(5);
        reply.ThreadUrl.ShouldBe("https://forum.test/threads/matching");
        reply.Body.ShouldBe("Rendered body");
    }

    [Test]
    public async Task CreatePostOnSiteAsync_ReplyModeWithSeveralMatchingThreads_ReturnsCandidatesWithoutPosting()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(postMode: ForumPostPostMode.ReplyToExistingElseNewThread)
        );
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
        var contentRenderer = new FakeForumPostContentRenderer();
        var service = CreateService(repository, submitter, contentRenderer);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.ThreadSelectionNeeded);
        result
            .ThreadCandidates.Select(thread => thread.Url)
            .ShouldBe(["https://forum.test/threads/1", "https://forum.test/threads/2"]);
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();
        repository.RecordedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostWithChosenThreadAsync_ThreadUrl_RepliesWithoutSearching()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(postMode: ForumPostPostMode.ReplyToExistingElseNewThread)
        );
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        var plan = await new AutoForumPostingPlanService(repository).GetPlanAsync(
            ForumPostTemplateType.Release,
            1
        );

        // Act
        var result = await service.CreatePostWithChosenThreadAsync(
            plan: plan,
            site: plan.FindSite(5)!,
            threadUrl: "https://forum.test/threads/chosen"
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        submitter.SearchedReleaseNames.ShouldBeEmpty();
        submitter
            .Replies.ShouldHaveSingleItem()
            .ThreadUrl.ShouldBe("https://forum.test/threads/chosen");
        repository.RecordedPostedLocations.ShouldHaveSingleItem().Url.ShouldBe(submitter.ReplyUrl);
    }

    [Test]
    public async Task CreatePostWithChosenThreadAsync_PostedMeanwhile_SkipsWithoutPosting()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter();
        var activityRepository = new Mock<IForumPostingActivityRepository>();
        var service = CreateService(
            repository: repository,
            submitter: submitter,
            activityRepository: activityRepository
        );

        var plan = await new AutoForumPostingPlanService(repository).GetPlanAsync(
            ForumPostTemplateType.Release,
            1
        );

        repository.PostedLocations.Add(AutoPostTestFactory.CreatePostedLocation());

        // Act
        var result = await service.CreatePostWithChosenThreadAsync(
            plan: plan,
            site: plan.FindSite(5)!,
            threadUrl: null
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.AlreadyPosted);
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();
        activityRepository.Invocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_Posted_RecordsPostedActivityTriggeredByUser()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter();
        var activityRepository = new Mock<IForumPostingActivityRepository>();
        var service = CreateService(
            repository: repository,
            submitter: submitter,
            activityRepository: activityRepository
        );

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        activityRepository.Verify(
            activities =>
                activities.AddAsync(
                    ForumPostTemplateType.Release,
                    1,
                    It.IsAny<string>(),
                    5,
                    It.IsAny<string?>(),
                    ForumPostingActivityKind.Posted,
                    ForumPostingActivityTrigger.User,
                    submitter.NewThreadUrl,
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    null,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task CreatePostOnSiteAsync_ReplyModeWithoutExistingThread_StartsNewThread()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(
                postMode: ForumPostPostMode.ReplyToExistingElseNewThread,
                threadPrefixIds: ["11", "23"]
            )
        );
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.PostedUrl.ShouldBe(submitter.NewThreadUrl);
        submitter.Replies.ShouldBeEmpty();

        var newThread = submitter.NewThreads.ShouldHaveSingleItem();
        newThread.TargetNodeId.ShouldBe("42");
        newThread.Title.ShouldBe("Some Movie 2021 1080p BluRay - GROUP");
        newThread.PrefixIds.ShouldBe(["11", "23"]);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_AlwaysNewThreadWithMatchingThreadWithoutOwnPost_StartsNewThread()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(postMode: ForumPostPostMode.AlwaysNewThread)
        );
        var submitter = new FakeForumPostSubmitter
        {
            ExistingThreads =
            [
                new ExistingThread(
                    "Some Movie 2021 1080p BluRay GROUP",
                    "https://forum.test/threads/matching"
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        submitter
            .ThreadUrlsCheckedForOwnPost.ShouldHaveSingleItem()
            .ShouldBe("https://forum.test/threads/matching");
        submitter.Replies.ShouldBeEmpty();
        submitter.NewThreads.ShouldHaveSingleItem().PrefixIds.ShouldBeEmpty();
    }

    [TestCase(ForumPostPostMode.ReplyToExistingElseNewThread)]
    [TestCase(ForumPostPostMode.AlwaysNewThread)]
    public async Task CreatePostOnSiteAsync_OwnPostInMatchingThreadNotRecorded_UpdatesItAndRecordsItInsteadOfPostingAgain(
        ForumPostPostMode postMode
    )
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule(postMode: postMode));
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
            OwnPostUrlsByThreadUrl =
            {
                ["https://forum.test/threads/2"] = "https://forum.test/threads/2/post-7",
            },
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.PostedUrl.ShouldBe(submitter.EditedPostUrl);
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();

        var editedPost = submitter.EditedPosts.ShouldHaveSingleItem();
        editedPost.RegistrationId.ShouldBe(5);
        editedPost.PostedUrl.ShouldBe("https://forum.test/threads/2/post-7");
        editedPost.Body.ShouldBe("Rendered body");
        repository
            .RecordedPostedLocations.ShouldHaveSingleItem()
            .Url.ShouldBe(submitter.EditedPostUrl);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_BlogWithReplyModeRule_SubmitsNewPostWithoutThreadSearch()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Blog",
                    AutoPostTestFactory.CreateRule(
                        postMode: ForumPostPostMode.ReplyToExistingElseNewThread
                    )
                ) with
                {
                    Kind = DistributionSiteKind.Blog,
                },
            ],
        };
        var submitter = new FakeForumPostSubmitter
        {
            ExistingThreads =
            [
                new ExistingThread(
                    "Some Movie 2021 1080p BluRay GROUP",
                    "https://forum.test/threads/matching"
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.PostedUrl.ShouldBe(submitter.NewPostUrl);
        submitter.SearchedReleaseNames.ShouldBeEmpty();
        submitter
            .SearchedBlogPostTitles.ShouldHaveSingleItem()
            .ShouldBe("Some Movie 2021 1080p BluRay - GROUP");
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();
        submitter.PublishedExistingPosts.ShouldBeEmpty();

        var newPost = submitter.NewPosts.ShouldHaveSingleItem();
        newPost.RegistrationId.ShouldBe(5);
        newPost.TargetNodeId.ShouldBe("42");
        newPost.Title.ShouldBe("Some Movie 2021 1080p BluRay - GROUP");
        newPost.Body.ShouldBe("Rendered body");
        repository
            .RecordedPostedLocations.ShouldHaveSingleItem()
            .Url.ShouldBe(submitter.NewPostUrl);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CreatePostOnSiteAsync_BlogWithOneOwnPostOfSameTitle_PublishesItWithNewContentAndRecordsItsUrl(
        bool isPublished
    )
    {
        // Arrange
        var repository = CreateBlogRepository();
        var submitter = new FakeForumPostSubmitter
        {
            ExistingBlogPosts =
            [
                new ExistingBlogPost(
                    Url: "https://blog.test/?p=17",
                    IsPublished: isPublished,
                    IsOwnedByAccount: true
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.PostedUrl.ShouldBe("https://blog.test/?p=17");
        submitter.NewPosts.ShouldBeEmpty();

        var publishedPost = submitter.PublishedExistingPosts.ShouldHaveSingleItem();
        publishedPost.RegistrationId.ShouldBe(5);
        publishedPost.PostedUrl.ShouldBe("https://blog.test/?p=17");
        publishedPost.Body.ShouldBe("Rendered body");
        repository
            .RecordedPostedLocations.ShouldHaveSingleItem()
            .Url.ShouldBe("https://blog.test/?p=17");
    }

    [Test]
    public async Task CreatePostOnSiteAsync_BlogWithPostOfOtherAuthor_SkipsWithoutTouchingIt()
    {
        // Arrange
        var repository = CreateBlogRepository();
        var submitter = new FakeForumPostSubmitter
        {
            ExistingBlogPosts =
            [
                new ExistingBlogPost(
                    Url: "https://blog.test/?p=17",
                    IsPublished: true,
                    IsOwnedByAccount: false
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.ExistingPostOfOtherAuthor);
        result.ExistingPostUrls.ShouldBe(["https://blog.test/?p=17"]);
        submitter.NewPosts.ShouldBeEmpty();
        submitter.PublishedExistingPosts.ShouldBeEmpty();
        repository.RecordedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_BlogWithSeveralPostsOfSameTitle_SkipsWithoutTouchingThem()
    {
        // Arrange
        var repository = CreateBlogRepository();
        var submitter = new FakeForumPostSubmitter
        {
            ExistingBlogPosts =
            [
                new ExistingBlogPost(
                    Url: "https://blog.test/?p=17",
                    IsPublished: false,
                    IsOwnedByAccount: true
                ),
                new ExistingBlogPost(
                    Url: "https://blog.test/?p=18",
                    IsPublished: true,
                    IsOwnedByAccount: true
                ),
            ],
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.SeveralExistingPosts);
        result.ExistingPostUrls.ShouldBe(["https://blog.test/?p=17", "https://blog.test/?p=18"]);
        submitter.NewPosts.ShouldBeEmpty();
        submitter.PublishedExistingPosts.ShouldBeEmpty();
        repository.RecordedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_SuccessfulPost_RecordsPostedLocation()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        var postedLocation = repository.RecordedPostedLocations.ShouldHaveSingleItem();
        postedLocation.EntityId.ShouldBe(1);
        postedLocation.DistributionSiteRegistrationId.ShouldBe(5);
        postedLocation.Url.ShouldBe(submitter.NewThreadUrl);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_LastPendingSite_MarksReleasePosted()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.UploadsMarkedPosted.ShouldBeTrue();
        repository.MarkedReleaseIds.ShouldHaveSingleItem().ShouldBe(1);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_AnotherSiteStillPending_DoesNotMarkReleasePosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Board",
                    AutoPostTestFactory.CreateRule()
                ),
                AutoPostTestFactory.CreateRegistration(
                    id: 6,
                    name: "Other",
                    AutoPostTestFactory.CreateRule()
                ),
            ],
        };
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.UploadsMarkedPosted.ShouldBeFalse();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_RenderErrors_FailsWithoutSubmitting()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(
            repository: repository,
            submitter: submitter,
            contentRenderer: new FakeForumPostContentRenderer { Errors = ["Unknown variable"] }
        );

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Failed);
        result.Errors.ShouldBe(["Unknown variable"]);
        submitter.NewThreads.ShouldBeEmpty();
        submitter.Replies.ShouldBeEmpty();
        repository.RecordedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_SubmitterThrows_FailsWithExceptionMessage()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter
        {
            ThrowOnSubmit = new InvalidOperationException("Login failed"),
        };
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Failed);
        result.Errors.ShouldBe(["Login failed"]);
        repository.RecordedPostedLocations.ShouldBeEmpty();
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_SubmitterThrowsAfterCancellation_PropagatesTheCancellation()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var submitter = new FakeForumPostSubmitter
        {
            ThrowOnSubmit = new OperationCanceledException(),
        };
        var service = CreateService(repository, submitter);
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        // Act
        var createPost = () =>
            service.CreatePostOnSiteAsync(
                entityType: ForumPostTemplateType.Release,
                entityId: 1,
                distributionSiteRegistrationId: 5,
                cancellationToken: cancellationTokenSource.Token
            );

        // Assert
        await createPost.ShouldThrowAsync<OperationCanceledException>();
        repository.RecordedPostedLocations.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_AlreadyPosted_IsSkipped()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        repository.PostedLocations.Add(AutoPostTestFactory.CreatePostedLocation());
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.AlreadyPosted);
        submitter.NewThreads.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_NoMatchingRule_IsSkipped()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease(resolution: ReleaseResolution.R720p)],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
        };
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.NoMatch);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_BlockedRelease_IsSkippedWithBlockedReason()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(qualityGateState: QualityGateState.Failed),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
        };
        var notificationService = new FakeNotificationService();
        var service = CreateService(
            repository: repository,
            submitter: new FakeForumPostSubmitter(),
            notificationService: notificationService
        );

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.Blocked);
        result.BlockedReason.ShouldBe(AutoPostBlockedReason.QualityGateNotPassed);
        notificationService.Created.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_UnknownRegistration_IsSkipped()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 99
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Skipped);
        result.SkipReason.ShouldBe(AutoPostSkipReason.SiteNotConfigured);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_StripDotsDisabled_SearchesWithTheRawReleaseName()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(
                postMode: ForumPostPostMode.ReplyToExistingElseNewThread
            ),
            stripDotsForThreadSearch: false
        );
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        submitter
            .SearchedReleaseNames.ShouldHaveSingleItem()
            .ShouldBe(AutoPostTestFactory.ReleaseName);
    }

    [Test]
    public async Task CreatePostOnSiteAsync_StripDotsEnabled_UsesTheSearchedNameAsNewThreadTitle()
    {
        // Arrange
        var repository = CreateRepository(
            AutoPostTestFactory.CreateRule(postMode: ForumPostPostMode.ReplyToExistingElseNewThread)
        );
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        submitter
            .SearchedReleaseNames.ShouldHaveSingleItem()
            .ShouldBe("Some Movie 2021 1080p BluRay - GROUP");
        submitter
            .NewThreads.ShouldHaveSingleItem()
            .Title.ShouldBe("Some Movie 2021 1080p BluRay - GROUP");
    }

    [Test]
    public async Task CreatePostOnSiteAsync_Collection_UsesTheCollectionNameAndRecordsACollectionPostedLocation()
    {
        // Arrange
        var repository = CreateCollectionRepository();
        var submitter = new FakeForumPostSubmitter();
        var service = CreateService(repository, submitter);

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityId: 4,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        result.UploadsMarkedPosted.ShouldBeTrue();
        submitter
            .NewThreads.ShouldHaveSingleItem()
            .Title.ShouldBe("Some Show S01 1080p WEB - GROUP");
        repository.ReleaseCollectionPostedLocations.ShouldHaveSingleItem().EntityId.ShouldBe(4);
        repository.PostedLocations.ShouldBeEmpty();
        repository.MarkedReleaseCollectionIds.ShouldBe([4]);
        repository.MarkedReleaseIds.ShouldBeEmpty();
    }

    [Test]
    public async Task CreatePostOnSiteAsync_SiteWithRecordedFailures_DeletesTheFailureRecord()
    {
        // Arrange
        var repository = CreateRepository(AutoPostTestFactory.CreateRule());
        repository.ForumPostingFailures.Add(
            new ForumPostingFailure
            {
                ReleaseId = 1,
                DistributionSiteRegistrationId = 5,
                FailedAttemptCount = 5,
                LastErrorMessage = "Flood control",
                State = ForumPostingFailureState.GaveUp,
            }
        );
        var service = CreateService(repository, new FakeForumPostSubmitter());

        // Act
        var result = await service.CreatePostOnSiteAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: 1,
            distributionSiteRegistrationId: 5
        );

        // Assert
        result.Status.ShouldBe(AutoPostResultStatus.Posted);
        repository.ForumPostingFailures.ShouldBeEmpty();
    }

    private static FakeAutoForumPostingRepository CreateRepository(
        ForumPostingRule rule,
        bool stripDotsForThreadSearch = true
    )
    {
        return new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(id: 5, name: "Board", rule) with
                {
                    StripDotsForThreadSearch = stripDotsForThreadSearch,
                },
            ],
        };
    }

    private static FakeAutoForumPostingRepository CreateBlogRepository()
    {
        return new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Blog",
                    AutoPostTestFactory.CreateRule()
                ) with
                {
                    Kind = DistributionSiteKind.Blog,
                },
            ],
        };
    }

    private static FakeAutoForumPostingRepository CreateCollectionRepository()
    {
        return new FakeAutoForumPostingRepository
        {
            ReleaseCollections = [AutoPostTestFactory.CreateReleaseCollection(id: 4)],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(
                    id: 5,
                    name: "Board",
                    rules: AutoPostTestFactory.CreateRule(
                        templateType: ForumPostTemplateType.ReleaseCollection
                    )
                ),
            ],
        };
    }

    private static AutoForumPostCreationService CreateService(
        FakeAutoForumPostingRepository repository,
        FakeForumPostSubmitter submitter,
        FakeForumPostContentRenderer? contentRenderer = null,
        FakeNotificationService? notificationService = null,
        Mock<IForumPostingActivityRepository>? activityRepository = null
    )
    {
        var planService = new AutoForumPostingPlanService(repository);

        return new AutoForumPostCreationService(
            planService: planService,
            repository: repository,
            contentRenderer: contentRenderer ?? new FakeForumPostContentRenderer(),
            submitter: submitter,
            notificationService: notificationService ?? new FakeNotificationService(),
            uploadsPostedStatusService: new UploadsPostedStatusService(planService, repository),
            activityRepository: (
                activityRepository ?? new Mock<IForumPostingActivityRepository>()
            ).Object,
            logger: NullLogger<AutoForumPostCreationService>.Instance
        );
    }
}
