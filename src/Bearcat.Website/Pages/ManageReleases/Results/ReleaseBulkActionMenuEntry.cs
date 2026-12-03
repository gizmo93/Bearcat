using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public sealed record ReleaseBulkActionMenuEntry(
    string Text,
    EventCallback OnSelect,
    IReadOnlyList<ReleaseBulkActionMenuEntry>? Options
)
{
    public static ReleaseBulkActionMenuEntry CreateAction(string text, EventCallback onSelect) =>
        new(Text: text, OnSelect: onSelect, Options: null);

    public static ReleaseBulkActionMenuEntry CreateSubmenu(
        string text,
        IReadOnlyList<ReleaseBulkActionMenuEntry> options
    ) => new(Text: text, OnSelect: default, Options: options);
}
