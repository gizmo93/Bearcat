namespace Bearcat.Website.Shared.BulkActions;

public sealed record BulkActionPreviewRow(string Label, int Count, bool IsSkipped)
{
    public static BulkActionPreviewRow CreateChange(string label, int count) =>
        new(Label: label, Count: count, IsSkipped: false);

    public static BulkActionPreviewRow CreateSkipped(string label, int count) =>
        new(Label: label, Count: count, IsSkipped: true);
}
