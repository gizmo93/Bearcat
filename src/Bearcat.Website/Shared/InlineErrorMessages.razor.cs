using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared;

public partial class InlineErrorMessages
{
    private const int LongMessageLength = 140;

    [Parameter]
    public IReadOnlyList<string>? Messages { get; set; }

    [Parameter]
    public string? Class { get; set; }

    private bool isExpanded;

    private IReadOnlyList<GroupedErrorMessage> Groups =>
        ErrorMessageList.GroupConsecutive(Messages);

    private GroupedErrorMessage LatestGroup => Groups.Last();

    private int TotalAttempts => Groups.Sum(group => group.Count);

    private bool CanExpand =>
        Groups.Count > 1
        || LatestGroup.Message.Length > LongMessageLength
        || LatestGroup.Message.Contains('\n');

    private string ToggleLabel =>
        Groups.Count > 1
            ? isExpanded
                ? L["HideAttempts"]
                : L["ShowAllAttempts", TotalAttempts]
            : isExpanded
                ? L["ShowLess"]
                : L["ShowMore"];

    private string CopyText => ErrorMessageList.FormatAsText(Messages);
}
