using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleaseBulkActionMenuButton : ComponentBase
{
    private readonly string searchInputId = $"release-bulk-action-search-{Guid.NewGuid():N}";
    private bool isOpen;
    private bool openedByTriggerClick;
    private ReleaseBulkActionMenuEntry? openedSubmenu;

    [Parameter]
    [EditorRequired]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public string Icon { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<ReleaseBulkActionMenuEntry> Entries { get; set; } = [];

    private IReadOnlyList<ReleaseBulkActionMenuEntry> VisibleEntries =>
        openedSubmenu?.Options ?? Entries;

    private static bool MatchesSearchQuery(CommandItemMetadata item, string searchQuery) =>
        (item.SearchText ?? string.Empty).Contains(
            searchQuery,
            StringComparison.CurrentCultureIgnoreCase
        );

    private void HandleTriggerClick()
    {
        if (openedByTriggerClick)
        {
            openedByTriggerClick = false;
            return;
        }

        Close();
    }

    private void HandleOpenChanged(bool open)
    {
        isOpen = open;
        openedByTriggerClick = open;

        if (!open)
        {
            openedSubmenu = null;
        }
    }

    private void ShowTopLevelEntries()
    {
        openedSubmenu = null;
    }

    private async Task SelectAsync(ReleaseBulkActionMenuEntry entry)
    {
        if (entry.Options is not null)
        {
            openedSubmenu = entry;
            return;
        }

        Close();
        await entry.OnSelect.InvokeAsync();
    }

    private void Close()
    {
        isOpen = false;
        openedByTriggerClick = false;
        openedSubmenu = null;
    }
}
