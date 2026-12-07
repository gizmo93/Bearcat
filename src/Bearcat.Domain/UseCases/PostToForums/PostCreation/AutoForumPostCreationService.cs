using Bearcat.Abstractions.DistributionSite;
using Bearcat.Abstractions.DistributionSite.Dto;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.Shared.ForumPosting;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace Bearcat.Domain.UseCases.PostToForums.PostCreation;

public class AutoForumPostCreationService(
    AutoForumPostingPlanService planService,
    IAutoForumPostingRepository repository,
    IForumPostContentRenderer contentRenderer,
    IForumPostSubmitter submitter,
    INotificationService notificationService,
    UploadsPostedStatusService uploadsPostedStatusService,
    IForumPostingActivityRepository activityRepository,
    ILogger<AutoForumPostCreationService> logger
)
{
    public async Task<AutoPostResult> CreatePostOnSiteAsync(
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

        return await CreatePostForPlannedSiteAsync(
            plan: plan,
            site: site,
            trigger: ForumPostingActivityTrigger.User,
            cancellationToken: cancellationToken
        );
    }

    public async Task<AutoPostResult> CreatePostForPlannedSiteAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingActivityTrigger trigger,
        CancellationToken cancellationToken = default
    )
    {
        return await CreatePostAsync(
            plan: plan,
            site: site,
            shouldSearchMatchingThread: true,
            chosenThreadUrl: null,
            trigger: trigger,
            cancellationToken: cancellationToken
        );
    }

    public async Task<AutoPostResult> CreatePostWithChosenThreadAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        string? threadUrl,
        CancellationToken cancellationToken = default
    )
    {
        return await CreatePostAsync(
            plan: plan,
            site: site,
            shouldSearchMatchingThread: false,
            chosenThreadUrl: threadUrl,
            trigger: ForumPostingActivityTrigger.User,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> CreatePostAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        bool shouldSearchMatchingThread,
        string? chosenThreadUrl,
        ForumPostingActivityTrigger trigger,
        CancellationToken cancellationToken
    )
    {
        if (site.Status == AutoPostSiteStatus.AlreadyPosted)
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.AlreadyPosted);
        }

        if (site.MatchedRule is null)
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.NoMatch);
        }

        var rule = site.MatchedRule;

        AutoPostResult result;

        try
        {
            result = await RenderAndSubmitPostAsync(
                plan: plan,
                site: site,
                rule: rule,
                shouldSearchMatchingThread: shouldSearchMatchingThread,
                chosenThreadUrl: chosenThreadUrl,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            result = AutoPostResult.Failed([exception.Message]);
        }

        if (result.Status == AutoPostResultStatus.Posted)
        {
            await repository.DeleteForumPostingFailureAsync(
                entityType: plan.EntityType,
                entityId: plan.EntityId,
                distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
                cancellationToken: cancellationToken
            );

            await CreatePostedNotificationAsync(
                plan: plan,
                site: site,
                postedUrl: result.PostedUrl!,
                cancellationToken: cancellationToken
            );
        }

        await RecordActivityAsync(
            plan: plan,
            site: site,
            trigger: trigger,
            result: result,
            cancellationToken: cancellationToken
        );

        return result;
    }

    private async Task RecordActivityAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingActivityTrigger trigger,
        AutoPostResult result,
        CancellationToken cancellationToken
    )
    {
        ForumPostingActivityKind? kind = result.Status switch
        {
            AutoPostResultStatus.Posted => ForumPostingActivityKind.Posted,
            AutoPostResultStatus.Failed => ForumPostingActivityKind.PostFailed,
            AutoPostResultStatus.ThreadSelectionNeeded =>
                ForumPostingActivityKind.ThreadSelectionNeeded,
            _ => null,
        };

        if (kind is null)
        {
            return;
        }

        await activityRepository.AddAsync(
            entityType: plan.EntityType,
            entityId: plan.EntityId,
            entityName: plan.EntityName,
            distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            distributionSiteRegistrationName: site.Registration.Name,
            kind: kind.Value,
            trigger: trigger,
            url: result.PostedUrl,
            forumPostingRuleName: site.MatchedRule?.Name,
            targetPath: site.MatchedRule?.TargetPathSnapshot,
            errorMessage: result.Status == AutoPostResultStatus.Failed
                ? string.Join(" ", result.Errors)
                : null,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> RenderAndSubmitPostAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        bool shouldSearchMatchingThread,
        string? chosenThreadUrl,
        CancellationToken cancellationToken
    )
    {
        var rendered = await contentRenderer.RenderAsync(
            entityId: plan.EntityId,
            forumPostTemplateId: rule.ForumPostTemplateId,
            distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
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

        if (site.Registration.Kind == DistributionSiteKind.Blog)
        {
            return await SubmitBlogPostAsync(
                plan: plan,
                site: site,
                rule: rule,
                body: rendered.Content,
                coverImageUrl: rendered.CoverImageUrl,
                cancellationToken: cancellationToken
            );
        }

        var matchingThreads = shouldSearchMatchingThread
            ? await FindMatchingThreadsAsync(
                plan: plan,
                site: site,
                rule: rule,
                cancellationToken: cancellationToken
            )
            : [];

        var threadUrlsToCheckForOwnPost = shouldSearchMatchingThread
            ? matchingThreads.Select(thread => thread.Url).ToList()
            : new[] { chosenThreadUrl }.OfType<string>().ToList();

        if (threadUrlsToCheckForOwnPost.Count > 0)
        {
            var ownPostUrl = await submitter.FindPostOfLoggedInUserAsync(
                registrationId: site.DistributionSiteRegistrationId,
                threadUrls: threadUrlsToCheckForOwnPost,
                cancellationToken: cancellationToken
            );

            if (ownPostUrl is not null)
            {
                return await UpdateOwnPostFoundOnForumAsync(
                    plan: plan,
                    site: site,
                    rule: rule,
                    ownPostUrl: ownPostUrl,
                    body: rendered.Content,
                    cancellationToken: cancellationToken
                );
            }
        }

        string? threadUrl;

        if (shouldSearchMatchingThread)
        {
            if (rule.PostMode == ForumPostPostMode.AlwaysNewThread)
            {
                threadUrl = null;
            }
            else if (matchingThreads.Count > 1)
            {
                return AutoPostResult.ThreadSelectionNeeded(matchingThreads);
            }
            else
            {
                threadUrl = matchingThreads.FirstOrDefault()?.Url;
            }
        }
        else
        {
            threadUrl = chosenThreadUrl;
        }

        if (await IsAlreadyPostedAsync(plan, site, cancellationToken))
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.AlreadyPosted);
        }

        var submittedPost = await SubmitReplyOrNewThreadAsync(
            plan: plan,
            site: site,
            rule: rule,
            threadUrl: threadUrl,
            body: rendered.Content,
            cancellationToken: cancellationToken
        );

        return await RecordPostedLocationAsync(
            plan: plan,
            site: site,
            rule: rule,
            submittedPost: submittedPost,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> SubmitBlogPostAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        string body,
        string? coverImageUrl,
        CancellationToken cancellationToken
    )
    {
        if (await IsAlreadyPostedAsync(plan, site, cancellationToken))
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.AlreadyPosted);
        }

        var postName = BuildPostName(plan, site);

        var existingPosts = await submitter.FindExistingPostsAsync(
            registrationId: site.DistributionSiteRegistrationId,
            title: postName,
            cancellationToken: cancellationToken
        );

        var existingPostUrls = existingPosts.Select(post => post.Url).ToList();

        if (existingPosts.Count > 1)
        {
            return AutoPostResult.SkippedForExistingPosts(
                AutoPostSkipReason.SeveralExistingPosts,
                existingPostUrls
            );
        }

        if (existingPosts.Count == 1 && !existingPosts.Single().IsOwnedByAccount)
        {
            return AutoPostResult.SkippedForExistingPosts(
                AutoPostSkipReason.ExistingPostOfOtherAuthor,
                existingPostUrls
            );
        }

        var submittedPost =
            existingPosts.Count == 1
                ? await submitter.PublishExistingPostAsync(
                    registrationId: site.DistributionSiteRegistrationId,
                    postedUrl: existingPosts.Single().Url,
                    body: body,
                    cancellationToken: cancellationToken
                )
                : await submitter.SubmitNewPostAsync(
                    registrationId: site.DistributionSiteRegistrationId,
                    targetNodeId: rule.TargetNodeId,
                    title: postName,
                    body: body,
                    coverImageUrl: coverImageUrl,
                    cancellationToken: cancellationToken
                );

        return await RecordPostedLocationAsync(
            plan: plan,
            site: site,
            rule: rule,
            submittedPost: submittedPost,
            cancellationToken: cancellationToken
        );
    }

    private async Task<AutoPostResult> RecordPostedLocationAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        SubmittedPost submittedPost,
        CancellationToken cancellationToken
    )
    {
        await repository.RecordPostedLocationAsync(
            entityType: plan.EntityType,
            entityId: plan.EntityId,
            distributionSiteRegistrationId: site.DistributionSiteRegistrationId,
            url: submittedPost.Url,
            forumPostTemplateId: rule.ForumPostTemplateId,
            cancellationToken: cancellationToken
        );

        logger.LogInformation(
            "Recorded posted location {Url} of {EntityType} {EntityId} on distribution site registration {DistributionSiteRegistrationId}",
            submittedPost.Url,
            plan.EntityType,
            plan.EntityId,
            site.DistributionSiteRegistrationId
        );

        var uploadsMarkedPosted =
            await uploadsPostedStatusService.MarkUploadsPostedWhenNoSiteIsLeftAsync(
                entityType: plan.EntityType,
                entityId: plan.EntityId,
                cancellationToken: cancellationToken
            );

        return AutoPostResult.Posted(submittedPost.Url, uploadsMarkedPosted);
    }

    private async Task<AutoPostResult> UpdateOwnPostFoundOnForumAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        string ownPostUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        if (await IsAlreadyPostedAsync(plan, site, cancellationToken))
        {
            return AutoPostResult.Skipped(AutoPostSkipReason.AlreadyPosted);
        }

        logger.LogInformation(
            "Found own post {OwnPostUrl} of {EntityType} {EntityId} on distribution site registration {DistributionSiteRegistrationId} that is not recorded; updating it instead of posting again",
            ownPostUrl,
            plan.EntityType,
            plan.EntityId,
            site.DistributionSiteRegistrationId
        );

        var editedPost = await submitter.EditPostAsync(
            registrationId: site.DistributionSiteRegistrationId,
            postedUrl: ownPostUrl,
            body: body,
            cancellationToken: cancellationToken
        );

        return await RecordPostedLocationAsync(
            plan: plan,
            site: site,
            rule: rule,
            submittedPost: editedPost,
            cancellationToken: cancellationToken
        );
    }

    private async Task<List<ExistingThread>> FindMatchingThreadsAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        CancellationToken cancellationToken
    )
    {
        var postName = BuildPostName(plan, site);

        var existingThreads = await submitter.FindExistingThreadsAsync(
            registrationId: site.DistributionSiteRegistrationId,
            targetNodeId: rule.TargetNodeId,
            releaseName: postName,
            cancellationToken: cancellationToken
        );

        return ForumThreadTitleMatcher.FindMatchingThreads(postName, existingThreads);
    }

    private async Task<bool> IsAlreadyPostedAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        CancellationToken cancellationToken
    )
    {
        var postedLocations = await repository.GetPostedLocationsAsync(
            entityType: plan.EntityType,
            entityIds: [plan.EntityId],
            cancellationToken: cancellationToken
        );

        return postedLocations.Any(location =>
            location.DistributionSiteRegistrationId == site.DistributionSiteRegistrationId
        );
    }

    private async Task<SubmittedPost> SubmitReplyOrNewThreadAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        ForumPostingRule rule,
        string? threadUrl,
        string body,
        CancellationToken cancellationToken
    )
    {
        if (threadUrl is not null)
        {
            return await submitter.SubmitReplyAsync(
                registrationId: site.DistributionSiteRegistrationId,
                threadUrl: threadUrl,
                body: body,
                cancellationToken: cancellationToken
            );
        }

        return await submitter.SubmitNewThreadAsync(
            registrationId: site.DistributionSiteRegistrationId,
            targetNodeId: rule.TargetNodeId,
            title: BuildPostName(plan, site),
            prefixIds: rule.ThreadPrefixIds,
            body: body,
            cancellationToken: cancellationToken
        );
    }

    private static string BuildPostName(AutoPostPlan plan, AutoPostSiteEntry site)
    {
        var postName = site.Registration.StripDotsForThreadSearch
            ? ReleaseNameFormatter.ToSpacedName(plan.EntityName)
            : plan.EntityName;

        return postName.Trim();
    }

    private async Task CreatePostedNotificationAsync(
        AutoPostPlan plan,
        AutoPostSiteEntry site,
        string postedUrl,
        CancellationToken cancellationToken
    )
    {
        var entityLabel =
            plan.EntityType == ForumPostTemplateType.Release ? "Release" : "Release collection";

        await notificationService.CreateAsync(
            kind: NotificationKind.AutomaticForumPostCreated,
            message: $"{entityLabel} '{plan.EntityName}' was posted automatically to '{site.Registration.Name}': {postedUrl}",
            cancellationToken: cancellationToken
        );
    }
}
