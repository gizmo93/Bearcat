using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageForumPostingRules.ReadModels;

public record ForumPostingRuleSummaryReadModel(
    int ForumPostingRuleId,
    int DistributionSiteRegistrationId,
    int SortOrder,
    string Name,
    string ConditionJson,
    string TargetNodeId,
    string TargetPathSnapshot,
    IReadOnlyList<string> ThreadPrefixIds,
    int ForumPostTemplateId,
    string ForumPostTemplateName,
    ForumPostTemplateType ForumPostTemplateType,
    ForumPostPostMode PostMode,
    bool IsEnabled,
    DateTime UpdatedAt
);
