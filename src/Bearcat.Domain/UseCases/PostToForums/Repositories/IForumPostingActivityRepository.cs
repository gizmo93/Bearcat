using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.PostToForums.Models;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.PostToForums.Repositories;

public interface IForumPostingActivityRepository
{
    Task AddAsync(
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
    );

    Task<PagedResult<ForumPostingActivityReadModel>> SearchAsync(
        ForumPostingActivitySearchQuery query,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<ForumPostingActivityKind, int>> GetCountsByKindAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default
    );

    Task DeleteExpiredActivitiesAsync(
        DateTime oldestOccurredAtToKeep,
        CancellationToken cancellationToken = default
    );
}
