using Bearcat.Abstractions.DistributionSite;
using Bearcat.Domain.UseCases.ManageForumPostingRules.ReadModels;
using Bearcat.Domain.ValueObjects;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageForumPostingRules;

public partial class ForumPostingRuleList : ComponentBase
{
    [Parameter, EditorRequired]
    public string Title { get; set; } = null!;

    [Parameter, EditorRequired]
    public List<ForumPostingRuleSummaryReadModel> Rules { get; set; } = null!;

    [Parameter]
    public string FilterText { get; set; } = string.Empty;

    [Parameter]
    public DistributionSiteKind RegistrationKind { get; set; }

    [Parameter]
    public EventCallback<(int OldIndex, int NewIndex)> OnReorder { get; set; }

    [Parameter]
    public EventCallback<(
        ForumPostingRuleSummaryReadModel Rule,
        bool IsEnabled
    )> OnToggleEnabled { get; set; }

    [Parameter]
    public EventCallback<ForumPostingRuleSummaryReadModel> OnEdit { get; set; }

    [Parameter]
    public EventCallback<ForumPostingRuleSummaryReadModel> OnDuplicate { get; set; }

    [Parameter]
    public EventCallback<ForumPostingRuleSummaryReadModel> OnDelete { get; set; }

    private const string RuleGridClass =
        "lg:grid-cols-[4.5rem_minmax(0,2.2fr)_minmax(0,1fr)_minmax(0,0.7fr)_5rem_4rem]";

    private Dictionary<int, string> conditionSummariesByRuleId = [];
    private List<ForumPostingRuleSummaryReadModel> visibleRules = [];

    private bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    protected override void OnParametersSet()
    {
        conditionSummariesByRuleId = Rules.ToDictionary(
            rule => rule.ForumPostingRuleId,
            rule => ForumPostingRuleConditionSummary.BuildSummary(L, rule.ConditionJson)
        );

        visibleRules = IsFiltering ? Rules.Where(MatchesFilter).ToList() : Rules;
    }

    private bool MatchesFilter(ForumPostingRuleSummaryReadModel rule)
    {
        var filterText = FilterText.Trim();

        return rule.Name.Contains(filterText, StringComparison.OrdinalIgnoreCase)
            || rule.TargetPathSnapshot.Contains(filterText, StringComparison.OrdinalIgnoreCase)
            || rule.ForumPostTemplateName.Contains(filterText, StringComparison.OrdinalIgnoreCase)
            || GetConditionSummary(rule).Contains(filterText, StringComparison.OrdinalIgnoreCase);
    }

    private int GetPosition(ForumPostingRuleSummaryReadModel rule) => Rules.IndexOf(rule) + 1;

    private string GetConditionSummary(ForumPostingRuleSummaryReadModel rule) =>
        conditionSummariesByRuleId[rule.ForumPostingRuleId];

    private bool ShouldShowPostMode(ForumPostingRuleSummaryReadModel rule)
    {
        return RegistrationKind == DistributionSiteKind.Forum
            && rule.PostMode != ForumPostPostMode.ReplyToExistingElseNewThread;
    }
}
