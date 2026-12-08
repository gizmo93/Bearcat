using System.Diagnostics;
using Bearcat.Abstractions.Configurations;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Configurations;
using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.PostCreation;
using Bearcat.Domain.UseCases.PostToForums.PostUpdate;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Domain.UseCases.PostToForums;

public class AutoForumPostingRunner(
    IAutoForumPostingRepository repository,
    IForumPostingActivityRepository activityRepository,
    AutoForumPostingPlanService planService,
    IServiceScopeFactory serviceScopeFactory,
    IApplicationConfigurationProvider configurationProvider,
    TimeProvider timeProvider
)
{
    private const int EntityBatchSize = 500;

    private const int FailedAttemptCountBeforeGivingUp = 5;

    private const int MaximumErrorMessageLength = 2000;

    private static readonly IReadOnlyList<TimeSpan> RetryDelaysByFailedAttemptCount =
    [
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(4),
        TimeSpan.FromHours(12),
    ];

    public async Task<AutoPostRunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var configuration = configurationProvider.GetConfiguration<AutoForumPostingConfiguration>();

        await activityRepository.DeleteExpiredActivitiesAsync(
            timeProvider.GetLocalNow().AddDays(-configuration.ActivityRetentionDays),
            cancellationToken
        );

        var registrationProgresses = new List<RegistrationRunProgress>();

        var releaseIds = await repository.GetQueuedReleaseIdsAsync(cancellationToken);

        await ProcessQueueAsync(
            entityType: ForumPostTemplateType.Release,
            entityIds: releaseIds,
            registrationProgresses: registrationProgresses,
            cancellationToken: cancellationToken
        );

        var releaseCollectionIds = await repository.GetQueuedReleaseCollectionIdsAsync(
            cancellationToken
        );

        await ProcessQueueAsync(
            entityType: ForumPostTemplateType.ReleaseCollection,
            entityIds: releaseCollectionIds,
            registrationProgresses: registrationProgresses,
            cancellationToken: cancellationToken
        );

        return new AutoPostRunResult(
            PostedCount: registrationProgresses.Sum(progress => progress.PostedCount),
            UpdatedCount: registrationProgresses.Sum(progress => progress.UpdatedCount),
            Failures: registrationProgresses.SelectMany(progress => progress.Failures).ToList()
        );
    }

    private async Task ProcessQueueAsync(
        ForumPostTemplateType entityType,
        IReadOnlyList<int> entityIds,
        List<RegistrationRunProgress> registrationProgresses,
        CancellationToken cancellationToken
    )
    {
        foreach (var entityIdBatch in entityIds.Chunk(EntityBatchSize))
        {
            var plans = await planService.GetPlansAsync(
                entityType: entityType,
                entityIds: entityIdBatch,
                cancellationToken: cancellationToken
            );

            var batchProgresses = await ProcessPlansPerRegistrationAsync(
                plans.Where(plan => !plan.IsBlocked).ToList(),
                cancellationToken
            );

            registrationProgresses.AddRange(batchProgresses);

            foreach (var plan in plans.Where(plan => plan.IsPostedWithoutOpenSite))
            {
                await repository.MarkUploadsPostedAsync(
                    entityType: plan.EntityType,
                    entityId: plan.EntityId,
                    cancellationToken: cancellationToken
                );
            }
        }
    }

    private async Task<List<RegistrationRunProgress>> ProcessPlansPerRegistrationAsync(
        IReadOnlyList<AutoPostPlan> plans,
        CancellationToken cancellationToken
    )
    {
        var registrationProgresses = plans
            .SelectMany(GetSitesToProcess)
            .Select(site => site.DistributionSiteRegistrationId)
            .Distinct()
            .Select(registrationId => new RegistrationRunProgress(registrationId))
            .ToList();

        var configuration = configurationProvider.GetConfiguration<AutoForumPostingConfiguration>();

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, configuration.MaxParallelDistributionSites),
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            registrationProgresses,
            parallelOptions,
            async (registrationProgress, registrationCancellationToken) =>
                await ProcessRegistrationAsync(
                    plans: plans,
                    progress: registrationProgress,
                    cancellationToken: registrationCancellationToken
                )
        );

        return registrationProgresses;
    }

    private async Task ProcessRegistrationAsync(
        IReadOnlyList<AutoPostPlan> plans,
        RegistrationRunProgress progress,
        CancellationToken cancellationToken
    )
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();

        var registrationServices = new RegistrationServices(
            PostCreationService: scope.ServiceProvider.GetRequiredService<AutoForumPostCreationService>(),
            PostUpdateService: scope.ServiceProvider.GetRequiredService<AutoForumPostUpdateService>(),
            Repository: scope.ServiceProvider.GetRequiredService<IAutoForumPostingRepository>(),
            NotificationService: scope.ServiceProvider.GetRequiredService<INotificationService>()
        );

        foreach (var plan in plans)
        {
            var site = GetSitesToProcess(plan)
                .FirstOrDefault(site =>
                    site.DistributionSiteRegistrationId == progress.DistributionSiteRegistrationId
                );

            if (site is not null)
            {
                await PostOrUpdateSiteAsync(
                    plan: plan,
                    site: site,
                    progress: progress,
                    registrationServices: registrationServices,
                    cancellationToken: cancellationToken
                );
            }
        }
    }

    private List<AutoPostSiteEntry> GetSitesToProcess(AutoPostPlan plan)
    {
        var pendingSites = plan.PendingSites.Where(site =>
            site.Registration.EnableAutomaticPosting && !IsPausedAfterFailures(site)
        );

        var updatableSites = plan.AutomaticallyUpdatableSites.Where(site =>
            !IsPausedAfterFailures(site)
        );

        return pendingSites.Concat(updatableSites).ToList();
    }

    private async Task PostOrUpdateSiteAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        RegistrationRunProgress progress,
        RegistrationServices registrationServices,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        await WaitForMinimumIntervalAsync(site, progress, cancellationToken);

        var isUpdate = site.PostedLocation is not null;

        var result = isUpdate
            ? await registrationServices.PostUpdateService.UpdatePostOfPlannedSiteAsync(
                plan: plan,
                site: site,
                trigger: ForumPostingActivityTrigger.BackgroundTask,
                cancellationToken: cancellationToken
            )
            : await registrationServices.PostCreationService.CreatePostForPlannedSiteAsync(
                plan: plan,
                site: site,
                trigger: ForumPostingActivityTrigger.BackgroundTask,
                cancellationToken: cancellationToken
            );

        if (
            result.Status
            is AutoPostResultStatus.Posted
                or AutoPostResultStatus.Updated
                or AutoPostResultStatus.Failed
        )
        {
            progress.LastAttemptTimestamp = Stopwatch.GetTimestamp();
        }

        if (result.Status == AutoPostResultStatus.Posted)
        {
            progress.PostedCount++;
        }
        else if (result.Status == AutoPostResultStatus.Updated)
        {
            progress.UpdatedCount++;
        }
        else if (result.Status == AutoPostResultStatus.Failed)
        {
            progress.Failures.Add(BuildFailure(plan, site, result.Errors));

            await RecordFailedAttemptAsync(
                plan: plan,
                site: site,
                errors: result.Errors,
                gaveUpNotificationKind: isUpdate
                    ? NotificationKind.AutomaticForumPostUpdateFailed
                    : NotificationKind.AutomaticForumPostFailed,
                actionDescription: isUpdate
                    ? $"updating the post of '{plan.EntityName}' in '{site.Registration.Name}'"
                    : $"posting {GetEntityLabel(plan)} '{plan.EntityName}' automatically to '{site.Registration.Name}'",
                registrationServices: registrationServices,
                cancellationToken: cancellationToken
            );
        }
        else if (result.Status == AutoPostResultStatus.ThreadSelectionNeeded)
        {
            await RecordWaitingForThreadSelectionAsync(
                plan: plan,
                site: site,
                threadCandidates: result.ThreadCandidates,
                registrationServices: registrationServices,
                cancellationToken: cancellationToken
            );
        }
    }

    private bool IsPausedAfterFailures(AutoPostSiteEntry site)
    {
        return site.Failure switch
        {
            { State: ForumPostingFailureState.GaveUp } => true,
            { State: ForumPostingFailureState.WaitingForThreadSelection } => true,
            { State: ForumPostingFailureState.RetryScheduled } failure => failure.NextAttemptAt
                > timeProvider.GetLocalNow(),
            _ => false,
        };
    }

    private static async Task WaitForMinimumIntervalAsync(
        AutoPostSiteEntry site,
        RegistrationRunProgress progress,
        CancellationToken cancellationToken
    )
    {
        if (progress.LastAttemptTimestamp is not { } lastAttemptTimestamp)
        {
            return;
        }

        var remaining =
            TimeSpan.FromSeconds(site.Registration.MinimumSecondsBetweenPosts)
            - Stopwatch.GetElapsedTime(lastAttemptTimestamp);

        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, cancellationToken);
        }
    }

    private async Task RecordFailedAttemptAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        IReadOnlyList<string> errors,
        NotificationKind gaveUpNotificationKind,
        string actionDescription,
        RegistrationServices registrationServices,
        CancellationToken cancellationToken
    )
    {
        var failedAttemptCount = (site.Failure?.FailedAttemptCount ?? 0) + 1;
        var hasGivenUp = failedAttemptCount >= FailedAttemptCountBeforeGivingUp;
        var errorMessage = TruncateErrorMessage(string.Join(" ", errors));

        await registrationServices.Repository.SaveForumPostingFailureAsync(
            entityType: plan.EntityType,
            entityId: plan.EntityId,
            distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            failedAttemptCount: failedAttemptCount,
            nextAttemptAt: hasGivenUp
                ? null
                : timeProvider.GetLocalNow()
                    + RetryDelaysByFailedAttemptCount[failedAttemptCount - 1],
            lastErrorMessage: errorMessage,
            state: hasGivenUp
                ? ForumPostingFailureState.GaveUp
                : ForumPostingFailureState.RetryScheduled,
            cancellationToken: cancellationToken
        );

        if (hasGivenUp)
        {
            await registrationServices.NotificationService.CreateAsync(
                kind: gaveUpNotificationKind,
                message: $"Gave up {actionDescription} after {failedAttemptCount} failed attempts: {errorMessage}",
                cancellationToken: cancellationToken
            );
        }
    }

    private static async Task RecordWaitingForThreadSelectionAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        IReadOnlyList<ExistingThread> threadCandidates,
        RegistrationServices registrationServices,
        CancellationToken cancellationToken
    )
    {
        var threadTitles = string.Join(" | ", threadCandidates.Select(thread => thread.Title));

        await registrationServices.Repository.SaveForumPostingFailureAsync(
            entityType: plan.EntityType,
            entityId: plan.EntityId,
            distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            failedAttemptCount: site.Failure?.FailedAttemptCount ?? 0,
            nextAttemptAt: null,
            lastErrorMessage: TruncateErrorMessage(
                $"Several matching threads found: {threadTitles}"
            ),
            state: ForumPostingFailureState.WaitingForThreadSelection,
            cancellationToken: cancellationToken
        );

        await registrationServices.NotificationService.CreateAsync(
            kind: NotificationKind.AutomaticForumPostFailed,
            message: $"Several matching threads were found for {GetEntityLabel(plan)} '{plan.EntityName}' in '{site.Registration.Name}'. Choose the thread in the post dialog.",
            cancellationToken: cancellationToken
        );
    }

    private static string TruncateErrorMessage(string errorMessage)
    {
        return errorMessage.Length <= MaximumErrorMessageLength
            ? errorMessage
            : errorMessage[..MaximumErrorMessageLength];
    }

    private static string GetEntityLabel(AutoPostPlan plan)
    {
        return plan.EntityType == ForumPostTemplateType.Release ? "release" : "release collection";
    }

    private static AutoPostRunFailure BuildFailure(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        IReadOnlyList<string> messages
    )
    {
        return new AutoPostRunFailure(
            EntityType: plan.EntityType,
            EntityId: plan.EntityId,
            EntityName: plan.EntityName,
            DistributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            DistributionSiteRegistrationName: site.Registration.Name,
            Messages: messages
        );
    }

    private sealed record RegistrationServices(
        AutoForumPostCreationService PostCreationService,
        AutoForumPostUpdateService PostUpdateService,
        IAutoForumPostingRepository Repository,
        INotificationService NotificationService
    );

    private sealed class RegistrationRunProgress(int distributionSiteRegistrationId)
    {
        public int DistributionSiteRegistrationId { get; } = distributionSiteRegistrationId;

        public int PostedCount { get; set; }

        public int UpdatedCount { get; set; }

        public List<AutoPostRunFailure> Failures { get; } = [];

        public long? LastAttemptTimestamp { get; set; }
    }
}
