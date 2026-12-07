using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.UseCases.PostToForums.Repositories;
using Bearcat.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Infrastructure.Database.Repositories;

public class ForumPostingActivityRepository(
    IBearcatReadDbContext dbRead,
    IBearcatWriteDbContext dbWrite,
    TimeProvider timeProvider
) : IForumPostingActivityRepository
{
    private const int MaximumErrorMessageLength = 2000;

    public async Task AddAsync(
        ForumPostTemplateType entityType,
        int entityId,
        string entityName,
        int? distributionSiteRegistrationId,
        string? distributionSiteRegistrationName,
        ForumPostingActivityKind kind,
        ForumPostingActivityTrigger trigger,
        string? url,
        string? forumPostingRuleName,
        string? targetPath,
        string? errorMessage,
        CancellationToken cancellationToken = default
    )
    {
        dbWrite.Add(
            new ForumPostingActivity
            {
                OccurredAt = timeProvider.GetLocalNow(),
                ReleaseId = entityType == ForumPostTemplateType.Release ? entityId : null,
                ReleaseCollectionId =
                    entityType == ForumPostTemplateType.ReleaseCollection ? entityId : null,
                EntityName = entityName,
                DistributionSiteRegistrationId = distributionSiteRegistrationId,
                DistributionSiteRegistrationName = distributionSiteRegistrationName,
                Kind = kind,
                Trigger = trigger,
                Url = url?.Trim(),
                ForumPostingRuleName = forumPostingRuleName,
                TargetPath = targetPath,
                ErrorMessage = errorMessage is { Length: > MaximumErrorMessageLength }
                    ? errorMessage[..MaximumErrorMessageLength]
                    : errorMessage,
            }
        );

        await dbWrite.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<ForumPostingActivityReadModel>> SearchAsync(
        ForumPostingActivitySearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var pageIndex = Math.Max(0, query.PageIndex);
        var activities = dbRead.ForumPostingActivities.AsQueryable();

        if (query.DistributionSiteRegistrationId is not null)
        {
            activities = activities.Where(activity =>
                activity.DistributionSiteRegistrationId == query.DistributionSiteRegistrationId
            );
        }

        if (query.Kind is not null)
        {
            activities = activities.Where(activity => activity.Kind == query.Kind);
        }

        var entityNameSearchTerm = SearchTextPatterns.TrimOrNullWhenEmpty(
            query.EntityNameSearchTerm
        );

        if (entityNameSearchTerm is not null)
        {
            var pattern = SearchTextPatterns.ToLowerCaseContainsPattern(entityNameSearchTerm);

            activities = activities.Where(activity =>
                EF.Functions.Like(activity.EntityName.ToLower(), pattern)
            );
        }

        var totalCount = await activities.CountAsync(cancellationToken);

        var items = await activities
            .OrderByDescending(activity => activity.OccurredAt)
            .ThenByDescending(activity => activity.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .Select(activity => new ForumPostingActivityReadModel(
                activity.Id,
                activity.OccurredAt,
                activity.ReleaseId,
                activity.ReleaseCollectionId,
                activity.EntityName,
                activity.DistributionSiteRegistrationId,
                activity.DistributionSiteRegistrationName,
                activity.Kind,
                activity.Trigger,
                activity.Url,
                activity.ForumPostingRuleName,
                activity.TargetPath,
                activity.ErrorMessage
            ))
            .ToListAsync(cancellationToken);

        return new PagedResult<ForumPostingActivityReadModel>(
            items,
            totalCount,
            pageIndex,
            pageSize
        );
    }

    public async Task<IReadOnlyDictionary<ForumPostingActivityKind, int>> GetCountsByKindAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default
    )
    {
        return await dbRead
            .ForumPostingActivities.Where(activity =>
                activity.OccurredAt >= from && activity.OccurredAt < to
            )
            .GroupBy(activity => activity.Kind)
            .Select(group => new { Kind = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.Kind, entry => entry.Count, cancellationToken);
    }

    public async Task DeleteExpiredActivitiesAsync(
        DateTime oldestOccurredAtToKeep,
        CancellationToken cancellationToken = default
    )
    {
        await dbWrite
            .ForumPostingActivities.Where(activity => activity.OccurredAt < oldestOccurredAtToKeep)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
