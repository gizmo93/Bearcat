using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record RecentPostingActivityReadModel(
    int Id,
    DateTime OccurredAt,
    int? ReleaseId,
    int? ReleaseCollectionId,
    string EntityName,
    string? DistributionSiteRegistrationName,
    ForumPostingActivityKind Kind,
    string? Url,
    string? ErrorMessage
);
