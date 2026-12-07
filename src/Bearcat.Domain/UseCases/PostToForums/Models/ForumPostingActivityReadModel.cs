using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.PostToForums.Models;

public sealed record ForumPostingActivityReadModel(
    int Id,
    DateTime OccurredAt,
    int? ReleaseId,
    int? ReleaseCollectionId,
    string EntityName,
    int? DistributionSiteRegistrationId,
    string? DistributionSiteRegistrationName,
    ForumPostingActivityKind Kind,
    ForumPostingActivityTrigger Trigger,
    string? Url,
    string? ForumPostingRuleName,
    string? TargetPath,
    string? ErrorMessage
);
