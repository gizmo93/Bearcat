namespace Bearcat.Website.Shared.BulkActions;

public sealed record BulkActionPreview(int ChangeCount, IReadOnlyList<BulkActionPreviewRow> Rows);
