using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.Shared.ForumPosting;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.PostToForums.PostUpdate;

public class AutoForumPostUpdateService(
    AutoForumPostingPlanService planService,
    IAutoForumPostingRepository repository,
    IForumPostContentRenderer contentRenderer,
    IForumPostSubmitter submitter,
    INotificationService notificationService,
    UploadsPostedStatusService uploadsPostedStatusService,
    IForumPostingActivityRepository activityRepository
)
{
    public async Task<AutoPostResult> UpdatePostOnSiteAsync(
        ForumPostTemplateType entityType,
        int entityId,
        int distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        var plan = await planService.GetPlanAsync(entityType, entityId, cancellationToken);

        if (plan.BlockedReason is not null)
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.Blocked, plan.BlockedReason);
        }

        var site = plan.FindSite(distributionSiteRegistrationId);

        if (site is null)
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.SiteNotConfigured);
        }

        return await UpdatePostOfPlannedSiteAsync(
            plan: plan,
            site: site,
            trigger: ForumPostingActivityTrigger.User,
            cancellationToken: cancellationToken
        );
    }

    public async Task<AutoPostResult> UpdatePostOfPlannedSiteAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingActivityTrigger trigger,
        CancellationToken cancellationToken = default
    )
    {
        if (site.PostedLocation is null)
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.NotPosted);
        }

        var target = new AutoPostUpdateTarget(
            PostedLocationId: site.PostedLocation.PostedLocationId,
            EntityType: plan.EntityType,
            EntityId: plan.EntityId,
            EntityName: plan.EntityName,
            DistributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            DistributionSiteRegistrationName: site.Registration.Name,
            PostedUrl: site.PostedLocation.Url,
            ForumPostTemplateId: site.ForumPostTemplateIdForUpdate
        );

        return await UpdatePostAndNotifyAsync(
            target: target,
            forumPostTemplateIdOverride: null,
            matchedRule: site.MatchedRule,
            trigger: trigger,
            cancellationToken: cancellationToken
        );
    }

    public async Task<AutoPostResult> UpdatePostedLocationAsync(
        int postedLocationId,
        int? forumPostTemplateIdOverride = null,
        CancellationToken cancellationToken = default
    )
    {
        var target = await repository.GetUpdateTargetAsync(postedLocationId, cancellationToken);

        return await UpdatePostAndNotifyAsync(
            target: target,
            forumPostTemplateIdOverride: forumPostTemplateIdOverride,
            matchedRule: null,
            trigger: ForumPostingActivityTrigger.User,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> UpdatePostAndNotifyAsync(
        AutoPostUpdateTarget target,
        int? forumPostTemplateIdOverride,
        ForumPostingRule? matchedRule,
        ForumPostingActivityTrigger trigger,
        CancellationToken cancellationToken
    )
    {
        var result = await UpdatePostAsync(
            target: target,
            forumPostTemplateIdOverride: forumPostTemplateIdOverride,
            cancellationToken: cancellationToken
        );

        if (result.Status == AutoPostResultStatus.Updated)
        {
            await repository.DeleteForumPostingFailureAsync(
                entityType: target.EntityType,
                entityId: target.EntityId,
                distributionSiteRegistrationId: target.DistributionSiteRegistrationId,
                cancellationToken: cancellationToken
            );

            await notificationService.CreateAsync(
                kind: NotificationKind.AutomaticForumPostUpdated,
                message: $"The post of '{target.EntityName}' in '{target.DistributionSiteRegistrationName}' was updated: {result.PostedUrl}",
                cancellationToken: cancellationToken
            );
        }

        await RecordActivityAsync(
            target: target,
            matchedRule: matchedRule,
            trigger: trigger,
            result: result,
            cancellationToken: cancellationToken
        );

        return result;
    }

    private async Task<AutoPostResult> UpdatePostAsync(
        AutoPostUpdateTarget target,
        int? forumPostTemplateIdOverride,
        CancellationToken cancellationToken
    )
    {
        var forumPostTemplateId = forumPostTemplateIdOverride ?? target.ForumPostTemplateId;

        if (forumPostTemplateId is null)
        {
            return AutoPostResult.Failed([
                $"No forum post template is known for the post at {target.PostedUrl}; pick one to update it.",
            ]);
        }

        try
        {
            return await RenderEditAndRecordPostAsync(
                target: target,
                forumPostTemplateId: forumPostTemplateId.Value,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return AutoPostResult.Failed([exception.Message]);
        }
    }

    private async Task RecordActivityAsync(
        AutoPostUpdateTarget target,
        ForumPostingRule? matchedRule,
        ForumPostingActivityTrigger trigger,
        AutoPostResult result,
        CancellationToken cancellationToken
    )
    {
        ForumPostingActivityKind? kind = result.Status switch
        {
            AutoPostResultStatus.Updated => ForumPostingActivityKind.Updated,
            AutoPostResultStatus.Failed => ForumPostingActivityKind.UpdateFailed,
            _ => null,
        };

        if (kind is null)
        {
            return;
        }

        await activityRepository.AddAsync(
            entityType: target.EntityType,
            entityId: target.EntityId,
            entityName: target.EntityName,
            distributionSiteRegistrationId: target.DistributionSiteRegistrationId,
            distributionSiteRegistrationName: target.DistributionSiteRegistrationName,
            kind: kind.Value,
            trigger: trigger,
            url: result.PostedUrl ?? target.PostedUrl,
            forumPostingRuleName: matchedRule?.Name,
            targetPath: matchedRule?.TargetPathSnapshot,
            errorMessage: result.Status == AutoPostResultStatus.Failed
                ? string.Join(" ", result.Errors)
                : null,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> RenderEditAndRecordPostAsync(
        AutoPostUpdateTarget target,
        int forumPostTemplateId,
        CancellationToken cancellationToken
    )
    {
        var rendered = await contentRenderer.RenderAsync(
            entityId: target.EntityId,
            forumPostTemplateId: forumPostTemplateId,
            distributionSiteRegistrationId: target.DistributionSiteRegistrationId,
            cancellationToken: cancellationToken
        );

        if (rendered.BlockedReasons.Count > 0)
        {
            return AutoPostResult.SkippedForServiceRestrictions(rendered.BlockedReasons);
        }

        if (!rendered.IsSuccess)
        {
            return AutoPostResult.Failed(rendered.Errors);
        }

        var editedPost = await submitter.EditPostAsync(
            registrationId: target.DistributionSiteRegistrationId,
            postedUrl: target.PostedUrl,
            body: rendered.Content,
            cancellationToken: cancellationToken
        );

        await repository.MarkPostedLocationUpdatedAsync(
            postedLocationId: target.PostedLocationId,
            url: editedPost.Url,
            forumPostTemplateId: forumPostTemplateId,
            cancellationToken: cancellationToken
        );

        var uploadsMarkedPosted =
            await uploadsPostedStatusService.MarkUploadsPostedWhenNoSiteIsLeftAsync(
                entityType: target.EntityType,
                entityId: target.EntityId,
                cancellationToken: cancellationToken
            );

        return AutoPostResult.Updated(editedPost.Url, uploadsMarkedPosted);
    }
}
