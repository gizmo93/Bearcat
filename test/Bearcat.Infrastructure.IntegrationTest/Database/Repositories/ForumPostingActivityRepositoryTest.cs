using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.ValueObjects;
using Bearcat.Infrastructure.Database;
using Bearcat.Infrastructure.Database.Repositories;
using Bearcat.IntegrationTest.Utils;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Bearcat.Infrastructure.IntegrationTest.Database.Repositories;

public class ForumPostingActivityRepositoryTest(DatabaseProvider databaseProvider)
    : BearcatIntegrationTest(databaseProvider)
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, 123, DateTimeKind.Utc);

    private ControllableTimeProvider timeProvider = null!;

    private ForumPostingActivityRepository repository = null!;

    [SetUp]
    public void Setup()
    {
        timeProvider = new ControllableTimeProvider(Now);

        repository = new ForumPostingActivityRepository(
            dbRead: ReadDbContext,
            dbWrite: CreateDbContext(),
            timeProvider: timeProvider
        );
    }

    [Test]
    public async Task SearchAsync_SeveralActivities_ReturnsNewestFirstWithHigherIdFirstOnEqualTime()
    {
        // Arrange
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(release, Now.AddMinutes(-5), url: "https://forum.test/oldest");
        await AddActivityAsync(release, Now, url: "https://forum.test/first-at-now");
        await AddActivityAsync(release, Now, url: "https://forum.test/second-at-now");

        // Act
        var result = await repository.SearchAsync(new ForumPostingActivitySearchQuery());

        // Assert
        result.TotalCount.ShouldBe(3);
        result
            .Items.Select(activity => activity.Url)
            .ShouldBe([
                "https://forum.test/second-at-now",
                "https://forum.test/first-at-now",
                "https://forum.test/oldest",
            ]);
    }

    [Test]
    public async Task SearchAsync_DistributionSiteRegistrationFilter_ReturnsOnlyActivitiesOfThatRegistration()
    {
        // Arrange
        var release = await AddReleaseAsync("Some.Movie.2021");
        var forumA = await AddRegistrationAsync("Forum A");
        var forumB = await AddRegistrationAsync("Forum B");
        await AddActivityAsync(release, Now, registration: forumA, url: "https://a.test/1");
        await AddActivityAsync(release, Now, registration: forumB, url: "https://b.test/1");
        await AddActivityAsync(release, Now, url: "https://manual.test/1");

        // Act
        var result = await repository.SearchAsync(
            new ForumPostingActivitySearchQuery(DistributionSiteRegistrationId: forumA.Id)
        );

        // Assert
        var activity = result.Items.ShouldHaveSingleItem();
        activity.Url.ShouldBe("https://a.test/1");
        activity.DistributionSiteRegistrationId.ShouldBe(forumA.Id);
        activity.DistributionSiteRegistrationName.ShouldBe("Forum A");
        result.TotalCount.ShouldBe(1);
    }

    [Test]
    public async Task SearchAsync_KindFilter_ReturnsOnlyActivitiesOfThatKind()
    {
        // Arrange
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(release, Now, kind: ForumPostingActivityKind.Posted);
        await AddActivityAsync(
            release: release,
            occurredAt: Now,
            kind: ForumPostingActivityKind.PostFailed,
            errorMessage: "Forum unreachable"
        );

        // Act
        var result = await repository.SearchAsync(
            new ForumPostingActivitySearchQuery(Kind: ForumPostingActivityKind.PostFailed)
        );

        // Assert
        var activity = result.Items.ShouldHaveSingleItem();
        activity.Kind.ShouldBe(ForumPostingActivityKind.PostFailed);
        activity.ErrorMessage.ShouldBe("Forum unreachable");
    }

    [Test]
    public async Task SearchAsync_EntityNameSearchTerm_MatchesCaseInsensitivePartOfTheName()
    {
        // Arrange
        var movie = await AddReleaseAsync("Some.MOVIE.2021.1080p");
        var show = await AddReleaseAsync("Other.Show.S01");
        await AddActivityAsync(movie, Now);
        await AddActivityAsync(show, Now);

        // Act
        var result = await repository.SearchAsync(
            new ForumPostingActivitySearchQuery(EntityNameSearchTerm: " movie.2021 ")
        );

        // Assert
        var activity = result.Items.ShouldHaveSingleItem();
        activity.EntityName.ShouldBe("Some.MOVIE.2021.1080p");
        activity.ReleaseId.ShouldBe(movie.Id);
        activity.ReleaseCollectionId.ShouldBeNull();
    }

    [Test]
    public async Task SearchAsync_SecondPage_ReturnsRemainingActivitiesAndTotalCount()
    {
        // Arrange
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(release, Now.AddMinutes(-2), url: "https://forum.test/1");
        await AddActivityAsync(release, Now.AddMinutes(-1), url: "https://forum.test/2");
        await AddActivityAsync(release, Now, url: "https://forum.test/3");

        // Act
        var result = await repository.SearchAsync(
            new ForumPostingActivitySearchQuery(PageIndex: 1, PageSize: 2)
        );

        // Assert
        result.TotalCount.ShouldBe(3);
        result.TotalPages.ShouldBe(2);
        result.Items.ShouldHaveSingleItem().Url.ShouldBe("https://forum.test/1");
    }

    [Test]
    public async Task SearchAsync_ReleaseDeleted_KeepsActivityWithItsNameButWithoutReleaseId()
    {
        // Arrange
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(release, Now);

        await DbContext.Releases.Where(r => r.Id == release.Id).ExecuteDeleteAsync();

        // Act
        var result = await repository.SearchAsync(new ForumPostingActivitySearchQuery());

        // Assert
        var activity = result.Items.ShouldHaveSingleItem();
        activity.ReleaseId.ShouldBeNull();
        activity.EntityName.ShouldBe("Some.Movie.2021");
    }

    [Test]
    public async Task GetCountsByKindAsync_ActivitiesAroundTheRange_CountsFromInclusiveToExclusive()
    {
        // Arrange
        var from = Now.Date;
        var to = from.AddDays(1);
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(
            release,
            from.AddTicks(-1000),
            kind: ForumPostingActivityKind.Posted
        );
        await AddActivityAsync(release, from, kind: ForumPostingActivityKind.Posted);
        await AddActivityAsync(release, Now, kind: ForumPostingActivityKind.Posted);
        await AddActivityAsync(release, Now, kind: ForumPostingActivityKind.Updated);
        await AddActivityAsync(release, Now, kind: ForumPostingActivityKind.PostFailed);
        await AddActivityAsync(release, to, kind: ForumPostingActivityKind.Updated);

        // Act
        var counts = await repository.GetCountsByKindAsync(from, to);

        // Assert
        counts.Count.ShouldBe(3);
        counts[ForumPostingActivityKind.Posted].ShouldBe(2);
        counts[ForumPostingActivityKind.Updated].ShouldBe(1);
        counts[ForumPostingActivityKind.PostFailed].ShouldBe(1);
    }

    [Test]
    public async Task DeleteExpiredActivitiesAsync_ActivitiesAroundTheOldestOccurredAtToKeep_DeletesOnlyOlderActivities()
    {
        // Arrange
        var oldestOccurredAtToKeep = Now.AddDays(-90);
        var release = await AddReleaseAsync("Some.Movie.2021");
        await AddActivityAsync(
            release,
            oldestOccurredAtToKeep.AddDays(-1),
            url: "https://forum.test/old"
        );
        await AddActivityAsync(
            release,
            oldestOccurredAtToKeep,
            url: "https://forum.test/oldest-kept"
        );
        await AddActivityAsync(release, Now, url: "https://forum.test/new");

        // Act
        await repository.DeleteExpiredActivitiesAsync(oldestOccurredAtToKeep);

        // Assert
        var remainingUrls = await ReadDbContext
            .ForumPostingActivities.OrderBy(activity => activity.Id)
            .Select(activity => activity.Url)
            .ToListAsync();
        remainingUrls.ShouldBe(["https://forum.test/oldest-kept", "https://forum.test/new"]);
    }

    private async Task AddActivityAsync(
        Release release,
        DateTime occurredAt,
        ForumPostingActivityKind kind = ForumPostingActivityKind.Posted,
        DistributionSiteRegistration? registration = null,
        string? url = "https://forum.test/threads/1",
        string? errorMessage = null
    )
    {
        timeProvider.Now = occurredAt;

        await repository.AddAsync(
            entityType: ForumPostTemplateType.Release,
            entityId: release.Id,
            entityName: release.Name,
            distributionSiteRegistrationId: registration?.Id,
            distributionSiteRegistrationName: registration?.Name,
            kind: kind,
            trigger: ForumPostingActivityTrigger.BackgroundTask,
            url: url,
            forumPostingRuleName: "Rule",
            targetPath: "Board > Movies",
            errorMessage: errorMessage
        );
    }

    private async Task<DistributionSiteRegistration> AddRegistrationAsync(string name)
    {
        var registration = new DistributionSiteRegistration
        {
            Name = name,
            DistributionSiteClassName = "TestForum",
            SerializedConfig = "{}",
            IsActive = true,
        };

        DbContext.DistributionSiteRegistrations.Add(registration);
        await DbContext.SaveChangesAsync();

        return registration;
    }

    private async Task<Release> AddReleaseAsync(string name)
    {
        var release = new Release
        {
            Name = name,
            CreatedAt = DateTime.UtcNow,
            ReleaseType = ReleaseType.Managed,
            ReleaseFolderPath = $"/tmp/{name}",
            ReleaseGroup = new ReleaseGroup
            {
                Name = $"{name} group",
                EnableAutomaticReuploads = false,
                NumberOfHoursUntilReupload = 24,
            },
        };

        DbContext.Releases.Add(release);
        await DbContext.SaveChangesAsync();

        return release;
    }
}
