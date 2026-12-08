using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public sealed class FakeAutoForumPostingRepository : IAutoForumPostingRepository
{
    private readonly Lock stateLock = new();

    public List<AutoPostRegistration> Registrations { get; init; } = [];

    public List<Release> Releases { get; init; } = [];

    public List<ReleaseCollection> ReleaseCollections { get; init; } = [];

    public List<AutoPostPostedLocation> PostedLocations { get; init; } = [];

    public List<AutoPostPostedLocation> ReleaseCollectionPostedLocations { get; init; } = [];

    public Dictionary<int, DateTime> LatestPostContentChangeTimes { get; init; } = [];

    public Dictionary<int, DateTime> ReleaseCollectionLatestPostContentChangeTimes { get; init; } =
    [];

    public List<AutoPostUpdateTarget> UpdateTargets { get; init; } = [];

    public List<ForumPostingFailure> ForumPostingFailures { get; init; } = [];

    public List<AutoPostPostedLocation> RecordedPostedLocations { get; } = [];

    public List<UpdatedPostedLocation> UpdatedPostedLocations { get; } = [];

    public List<int> MarkedReleaseIds { get; } = [];

    public List<int> MarkedReleaseCollectionIds { get; } = [];

    public int PlanningRoundCount { get; private set; }

    public DateTime Now { get; set; } = new(2026, 9, 16, 12, 0, 0, DateTimeKind.Unspecified);

    public Task<IReadOnlyList<AutoPostRegistration>> GetRegistrationsWithEnabledRulesAsync(
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult<IReadOnlyList<AutoPostRegistration>>(Registrations);
    }

    public Task<IReadOnlyList<int>> GetQueuedReleaseIdsAsync(
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult<IReadOnlyList<int>>(Releases.Select(release => release.Id).ToList());
    }

    public Task<IReadOnlyList<int>> GetQueuedReleaseCollectionIdsAsync(
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult<IReadOnlyList<int>>(
            ReleaseCollections.Select(collection => collection.Id).ToList()
        );
    }

    public Task<IReadOnlyList<Release>> GetReleasesForRoutingAsync(
        IReadOnlyList<int> releaseIds,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            PlanningRoundCount++;

            return Task.FromResult<IReadOnlyList<Release>>(
                Releases.Where(release => releaseIds.Contains(release.Id)).ToList()
            );
        }
    }

    public Task<IReadOnlyList<ReleaseCollection>> GetReleaseCollectionsForRoutingAsync(
        IReadOnlyList<int> releaseCollectionIds,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            PlanningRoundCount++;

            return Task.FromResult<IReadOnlyList<ReleaseCollection>>(
                ReleaseCollections
                    .Where(collection => releaseCollectionIds.Contains(collection.Id))
                    .ToList()
            );
        }
    }

    public Task<IReadOnlyList<AutoPostPostedLocation>> GetPostedLocationsAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            return Task.FromResult<IReadOnlyList<AutoPostPostedLocation>>(
                GetPostedLocations(entityType)
                    .Where(location => entityIds.Contains(location.EntityId))
                    .ToList()
            );
        }
    }

    public Task<IReadOnlyDictionary<int, DateTime>> GetLatestPostContentChangeTimesAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        var latestPostContentChangeTimes =
            entityType == ForumPostTemplateType.Release
                ? LatestPostContentChangeTimes
                : ReleaseCollectionLatestPostContentChangeTimes;

        return Task.FromResult<IReadOnlyDictionary<int, DateTime>>(
            latestPostContentChangeTimes
                .Where(entry => entityIds.Contains(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value)
        );
    }

    public Task<IReadOnlyList<ForumPostingFailure>> GetForumPostingFailuresAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            return Task.FromResult<IReadOnlyList<ForumPostingFailure>>(
                ForumPostingFailures
                    .Where(failure =>
                        GetEntityId(failure, entityType) is { } entityId
                        && entityIds.Contains(entityId)
                    )
                    .ToList()
            );
        }
    }

    public Task SaveForumPostingFailureAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        int failedAttemptCount,
        DateTime? nextAttemptAt,
        string lastErrorMessage,
        ForumPostingFailureState state,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            var failure = FindForumPostingFailure(
                entityType: entityType,
                entityId: entityId,
                distributionSiteRegistrationId: distributionSiteRegistrationId
            );

            if (failure is null)
            {
                failure = new ForumPostingFailure
                {
                    ReleaseId = entityType == ForumPostTemplateType.Release ? entityId : null,
                    ReleaseCollectionId =
                        entityType == ForumPostTemplateType.ReleaseCollection ? entityId : null,
                    DistributionSiteRegistrationId = distributionSiteRegistrationId,
                };

                ForumPostingFailures.Add(failure);
            }

            failure.FailedAttemptCount = failedAttemptCount;
            failure.NextAttemptAt = nextAttemptAt;
            failure.LastErrorMessage = lastErrorMessage;
            failure.State = state;

            return Task.CompletedTask;
        }
    }

    public Task DeleteForumPostingFailureAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            var failure = FindForumPostingFailure(
                entityType: entityType,
                entityId: entityId,
                distributionSiteRegistrationId: distributionSiteRegistrationId
            );

            if (failure is not null)
            {
                ForumPostingFailures.Remove(failure);
            }

            return Task.CompletedTask;
        }
    }

    public Task<AutoPostUpdateTarget> GetUpdateTargetAsync(
        int postedLocationId,
        CancellationToken cancellationToken = default
    )
    {
        return Task.FromResult(
            UpdateTargets.First(target => target.PostedLocationId == postedLocationId)
        );
    }

    public Task RecordPostedLocationAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        string url,
        int forumPostTemplateId,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            var postedLocations = GetPostedLocations(entityType);
            var postedLocation = new AutoPostPostedLocation(
                PostedLocationId: postedLocations.Count + 1,
                EntityId: entityId,
                DistributionSiteRegistrationId: distributionSiteRegistrationId,
                ForumPostTemplateId: forumPostTemplateId,
                Url: url,
                CreatedAt: Now,
                ContentUpdatedAt: Now
            );

            RecordedPostedLocations.Add(postedLocation);
            postedLocations.Add(postedLocation);

            return Task.CompletedTask;
        }
    }

    public Task MarkPostedLocationUpdatedAsync(
        int postedLocationId,
        string url,
        int forumPostTemplateId,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            UpdatedPostedLocations.Add(
                new UpdatedPostedLocation(postedLocationId, url, forumPostTemplateId)
            );

            var postedLocations = PostedLocations.Any(location =>
                location.PostedLocationId == postedLocationId
            )
                ? PostedLocations
                : ReleaseCollectionPostedLocations;

            var index = postedLocations.FindIndex(location =>
                location.PostedLocationId == postedLocationId
            );

            postedLocations[index] = postedLocations[index] with
            {
                Url = url,
                ForumPostTemplateId = forumPostTemplateId,
                ContentUpdatedAt = Now,
            };

            return Task.CompletedTask;
        }
    }

    public Task MarkUploadsPostedAsync(
        ForumPostTemplateType entityType,
        int entityId,
        CancellationToken cancellationToken = default
    )
    {
        lock (stateLock)
        {
            var markedIds =
                entityType == ForumPostTemplateType.Release
                    ? MarkedReleaseIds
                    : MarkedReleaseCollectionIds;

            markedIds.Add(entityId);

            return Task.CompletedTask;
        }
    }

    private List<AutoPostPostedLocation> GetPostedLocations(ForumPostTemplateType entityType)
    {
        return entityType == ForumPostTemplateType.Release
            ? PostedLocations
            : ReleaseCollectionPostedLocations;
    }

    private ForumPostingFailure? FindForumPostingFailure(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId
    )
    {
        return ForumPostingFailures.FirstOrDefault(failure =>
            GetEntityId(failure, entityType) == entityId
            && failure.DistributionSiteRegistrationId == distributionSiteRegistrationId
        );
    }

    private static int? GetEntityId(ForumPostingFailure failure, ForumPostTemplateType entityType)
    {
        return entityType == ForumPostTemplateType.Release
            ? failure.ReleaseId
            : failure.ReleaseCollectionId;
    }
}
