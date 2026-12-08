using Bearcat.Domain.Shared.ForumPostingRules;
using Bearcat.Website.Localization;
using Microsoft.Extensions.Localization;

namespace Bearcat.Website.Pages.ManageForumPostingRules;

public static class ForumPostingRuleConditionSummary
{
    public static string BuildSummary(IStringLocalizer<UiResource> localizer, string conditionJson)
    {
        if (!RuleConditionSerializer.TryDeserialize(conditionJson, out var condition))
        {
            return string.Empty;
        }

        return BuildNodeSummary(localizer, condition, isNested: false);
    }

    private static string BuildNodeSummary(
        IStringLocalizer<UiResource> localizer,
        RuleCondition condition,
        bool isNested
    )
    {
        return condition.Kind switch
        {
            RuleConditionKind.All => BuildGroupSummary(
                localizer: localizer,
                condition: condition,
                joiner: localizer["ConditionSummaryAnd"],
                isNested: isNested
            ),
            RuleConditionKind.Any => BuildGroupSummary(
                localizer: localizer,
                condition: condition,
                joiner: localizer["ConditionSummaryOr"],
                isNested: isNested
            ),
            RuleConditionKind.Not =>
                $"{localizer["ConditionSummaryNot"]} ({BuildNodeSummary(localizer, condition.Child!, isNested: false)})",
            _ => BuildComparisonSummary(localizer, condition),
        };
    }

    private static string BuildGroupSummary(
        IStringLocalizer<UiResource> localizer,
        RuleCondition condition,
        string joiner,
        bool isNested
    )
    {
        var childSummaries = condition
            .Children.Select(child => BuildNodeSummary(localizer, child, isNested: true))
            .ToList();

        var summary = string.Join($" {joiner} ", childSummaries);

        return isNested && childSummaries.Count > 1 ? $"({summary})" : summary;
    }

    private static string BuildComparisonSummary(
        IStringLocalizer<UiResource> localizer,
        RuleCondition condition
    )
    {
        var fieldAndOperator =
            $"{localizer.LocalizeRuleField(condition.Field)} {localizer.Localize(condition.Operator)}";

        if (!condition.Operator.NeedsValue())
        {
            return fieldAndOperator;
        }

        var value = condition.Operator.IsMultiValue()
            ? string.Join(", ", condition.Values.Select(item => FormatValue(localizer, item)))
            : FormatValue(localizer, condition.Value);

        return $"{fieldAndOperator} {value}";
    }

    private static string FormatValue(IStringLocalizer<UiResource> localizer, string value)
    {
        return value switch
        {
            "true" => localizer["Yes"],
            "false" => localizer["No"],
            _ => value,
        };
    }
}
