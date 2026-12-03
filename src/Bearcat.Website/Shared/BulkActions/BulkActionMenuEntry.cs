using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.BulkActions;

public sealed record BulkActionMenuEntry(
    string Text,
    EventCallback OnSelect,
    IReadOnlyList<BulkActionMenuEntry>? Options
)
{
    public static BulkActionMenuEntry CreateAction(string text, EventCallback onSelect) =>
        new(Text: text, OnSelect: onSelect, Options: null);

    public static BulkActionMenuEntry CreateSubmenu(
        string text,
        IReadOnlyList<BulkActionMenuEntry> options
    ) => new(Text: text, OnSelect: default, Options: options);
}
