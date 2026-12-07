using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.PostToForums.Models;

public sealed record ForumPostingActivitySearchQuery(
    int PageIndex = 0,
    int PageSize = 25,
    int? DistributionSiteRegistrationId = null,
    ForumPostingActivityKind? Kind = null,
    string? EntityNameSearchTerm = null
);
