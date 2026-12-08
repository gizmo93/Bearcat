using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.ValueObjects;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public class AutoForumPostingPlanServiceTest
{
    [Test]
    public async Task GetPlanAsync_QualityGateNotPassed_IsBlockedWithoutSites()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(qualityGateState: QualityGateState.Failed),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.BlockedReason.ShouldBe(AutoPostBlockedReason.QualityGateNotPassed);
        plan.Sites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_ManuallyApprovedQualityGate_IsNotBlocked()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(
                    qualityGateState: QualityGateState.ManuallyApproved
                ),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.IsBlocked.ShouldBeFalse();
        plan.Sites.ShouldHaveSingleItem().Status.ShouldBe(AutoPostSiteStatus.Matched);
    }

    [Test]
    public async Task GetPlanAsync_MissingClassification_IsBlocked()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease(withClassification: false)],
            Registrations = [AutoPostTestFactory.CreateRegistration()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.BlockedReason.ShouldBe(AutoPostBlockedReason.ClassificationMissing);
        plan.Sites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_PostedLocationForRegistration_ReportsAlreadyPosted()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations = [AutoPostTestFactory.CreatePostedLocation()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        var site = plan.Sites.ShouldHaveSingleItem();
        site.Status.ShouldBe(AutoPostSiteStatus.AlreadyPosted);
        site.PostedLocation.ShouldNotBeNull().Url.ShouldBe("https://forum.test/threads/1");
        plan.PendingSites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_AlreadyPosted_KeepsTheMatchingRuleAndTheStoredTemplate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    postedLocationId: 9,
                    forumPostTemplateId: 3
                ),
            ],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        var site = plan.Sites.ShouldHaveSingleItem();
        site.Status.ShouldBe(AutoPostSiteStatus.AlreadyPosted);
        var postedLocation = site.PostedLocation.ShouldNotBeNull();
        postedLocation.PostedLocationId.ShouldBe(9);
        postedLocation.ForumPostTemplateId.ShouldBe(3);
        site.MatchedRule.ShouldNotBeNull().ForumPostTemplateId.ShouldBe(7);
        site.ForumPostTemplateIdForUpdate.ShouldBe(3);
    }

    [Test]
    public async Task GetPlanAsync_AlreadyPostedWithoutStoredTemplate_FallsBackToTheRuleTemplate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations = [AutoPostTestFactory.CreatePostedLocation()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.Sites.ShouldHaveSingleItem().ForumPostTemplateIdForUpdate.ShouldBe(7);
    }

    [Test]
    public async Task GetPlanAsync_UploadNewerThanThePost_NeedsContentUpdate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations = [AutoPostTestFactory.CreatePostedLocation()],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.Sites.ShouldHaveSingleItem().NeedsContentUpdate.ShouldBeTrue();
        plan.UpdatableSites.ShouldHaveSingleItem().DistributionSiteRegistrationId.ShouldBe(5);
    }

    [Test]
    public async Task GetPlanAsync_ContentUpdatedAfterTheUpload_NeedsNoContentUpdate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    contentUpdatedAt: AutoPostTestFactory.ReuploadedAt.AddMinutes(5)
                ),
            ],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.Sites.ShouldHaveSingleItem().NeedsContentUpdate.ShouldBeFalse();
        plan.UpdatableSites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_ReleaseWithoutCompletedUploads_NeedsNoContentUpdate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations = [AutoPostTestFactory.CreatePostedLocation()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.Sites.ShouldHaveSingleItem().NeedsContentUpdate.ShouldBeFalse();
        plan.UpdatableSites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_ManualRegistration_HasNoAutomaticallyUpdatableSites()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations = [AutoPostTestFactory.CreatePostedLocation()],
            LatestPostContentChangeTimes = { [1] = AutoPostTestFactory.ReuploadedAt },
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.UpdatableSites.ShouldHaveSingleItem();
        plan.AutomaticallyUpdatableSites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_PostedLocationWithoutRegistration_IsIgnored()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease()],
            Registrations = [AutoPostTestFactory.CreateRegistration(id: 5)],
            PostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(
                    distributionSiteRegistrationId: null,
                    url: "https://manual.test/1"
                ),
            ],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        plan.Sites.ShouldHaveSingleItem().Status.ShouldBe(AutoPostSiteStatus.Matched);
    }

    [Test]
    public async Task GetPlanAsync_MatchingRule_ReportsRuleAndTarget()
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
                    rules: AutoPostTestFactory.CreateRule(
                        id: 3,
                        threadPrefixIds: ["11"],
                        postMode: ForumPostPostMode.ReplyToExistingElseNewThread
                    )
                ),
            ],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        var site = plan.Sites.ShouldHaveSingleItem();
        site.Registration.Name.ShouldBe("Board");
        site.Status.ShouldBe(AutoPostSiteStatus.Matched);

        var rule = site.MatchedRule.ShouldNotBeNull();
        rule.Id.ShouldBe(3);
        rule.Name.ShouldBe("Rule 3");
        rule.TargetNodeId.ShouldBe("42");
        rule.TargetPathSnapshot.ShouldBe("Board › Movies › HD");
        rule.ThreadPrefixIds.ShouldBe(["11"]);
        rule.ForumPostTemplateId.ShouldBe(7);
        rule.PostMode.ShouldBe(ForumPostPostMode.ReplyToExistingElseNewThread);
    }

    [Test]
    public async Task GetPlanAsync_NoRuleMatches_ReportsNoMatch()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases = [AutoPostTestFactory.CreateRelease(resolution: ReleaseResolution.R720p)],
            Registrations = [AutoPostTestFactory.CreateRegistration()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.Release, 1);

        // Assert
        var site = plan.Sites.ShouldHaveSingleItem();
        site.Status.ShouldBe(AutoPostSiteStatus.NoMatch);
        site.MatchedRule.ShouldBeNull();
    }

    [Test]
    public async Task GetPlansAsync_SeveralReleases_ReturnsOnePlanPerRequestedId()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            Releases =
            [
                AutoPostTestFactory.CreateRelease(id: 1),
                AutoPostTestFactory.CreateRelease(id: 2, resolution: ReleaseResolution.R720p),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration()],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plans = await service.GetPlansAsync(ForumPostTemplateType.Release, [2, 1]);

        // Assert
        plans.Select(plan => plan.EntityId).ShouldBe([2, 1]);
        plans[0].Sites.ShouldHaveSingleItem().Status.ShouldBe(AutoPostSiteStatus.NoMatch);
        plans[1].Sites.ShouldHaveSingleItem().Status.ShouldBe(AutoPostSiteStatus.Matched);
    }

    [Test]
    public async Task GetPlanAsync_CollectionWithOneMemberFailingTheQualityGate_IsBlocked()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections =
            [
                AutoPostTestFactory.CreateReleaseCollection(
                    id: 4,
                    releases:
                    [
                        AutoPostTestFactory.CreateRelease(id: 1),
                        AutoPostTestFactory.CreateRelease(
                            id: 2,
                            qualityGateState: QualityGateState.Failed
                        ),
                    ]
                ),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration(rules: CreateCollectionRule())],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.ReleaseCollection, 4);

        // Assert
        plan.BlockedReason.ShouldBe(AutoPostBlockedReason.QualityGateNotPassed);
        plan.Sites.ShouldBeEmpty();
    }

    [Test]
    public async Task GetPlanAsync_CollectionWithoutClassifiedMembers_IsBlockedByMissingClassification()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections =
            [
                AutoPostTestFactory.CreateReleaseCollection(
                    id: 4,
                    releases:
                    [
                        AutoPostTestFactory.CreateRelease(id: 1, withClassification: false),
                        AutoPostTestFactory.CreateRelease(id: 2, withClassification: false),
                    ]
                ),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration(rules: CreateCollectionRule())],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.ReleaseCollection, 4);

        // Assert
        plan.BlockedReason.ShouldBe(AutoPostBlockedReason.ClassificationMissing);
    }

    [Test]
    public async Task GetPlanAsync_CollectionWithOneClassifiedMember_IsNotBlocked()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections =
            [
                AutoPostTestFactory.CreateReleaseCollection(
                    id: 4,
                    releases:
                    [
                        AutoPostTestFactory.CreateRelease(id: 1),
                        AutoPostTestFactory.CreateRelease(id: 2, withClassification: false),
                    ]
                ),
            ],
            Registrations = [AutoPostTestFactory.CreateRegistration(rules: CreateCollectionRule())],
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.ReleaseCollection, 4);

        // Assert
        plan.IsBlocked.ShouldBeFalse();
        plan.EntityType.ShouldBe(ForumPostTemplateType.ReleaseCollection);
        plan.EntityName.ShouldBe(AutoPostTestFactory.ReleaseCollectionName);
        plan.Sites.ShouldHaveSingleItem().Status.ShouldBe(AutoPostSiteStatus.Matched);
    }

    [Test]
    public async Task GetPlanAsync_CollectionUploadNewerThanThePost_NeedsContentUpdate()
    {
        // Arrange
        var repository = new FakeAutoForumPostingRepository
        {
            ReleaseCollections = [AutoPostTestFactory.CreateReleaseCollection(id: 4)],
            Registrations =
            [
                AutoPostTestFactory.CreateRegistration(id: 5, rules: CreateCollectionRule()),
            ],
            ReleaseCollectionPostedLocations =
            [
                AutoPostTestFactory.CreatePostedLocation(postedLocationId: 9, entityId: 4),
            ],
            ReleaseCollectionLatestPostContentChangeTimes =
            {
                [4] = AutoPostTestFactory.ReuploadedAt,
            },
        };
        var service = new AutoForumPostingPlanService(repository);

        // Act
        var plan = await service.GetPlanAsync(ForumPostTemplateType.ReleaseCollection, 4);

        // Assert
        var site = plan.Sites.ShouldHaveSingleItem();
        site.Status.ShouldBe(AutoPostSiteStatus.AlreadyPosted);
        site.NeedsContentUpdate.ShouldBeTrue();
        plan.UpdatableSites.ShouldHaveSingleItem()
            .PostedLocation.ShouldNotBeNull()
            .PostedLocationId.ShouldBe(9);
    }

    private static ForumPostingRule CreateCollectionRule(int id = 1, int sortOrder = 0)
    {
        return AutoPostTestFactory.CreateRule(
            id: id,
            sortOrder: sortOrder,
            templateType: ForumPostTemplateType.ReleaseCollection
        );
    }
}
