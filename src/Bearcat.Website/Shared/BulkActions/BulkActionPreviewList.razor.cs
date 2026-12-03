using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.BulkActions;

public partial class BulkActionPreviewList : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public BulkActionPreview Preview { get; set; } = null!;
}
