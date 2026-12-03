using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.BulkActions;

public partial class PostQueueRequeueDialog : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public string ScopeDescription { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public Func<Task<BulkActionPreview>> LoadPreviewAsync { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public Func<Task<string>> ApplyChangeAsync { get; set; } = null!;

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private BulkActionPreview? preview;
    private bool isRequeueing;

    private bool CanRequeue => preview is { ChangeCount: > 0 } && !isRequeueing;

    protected override async Task OnInitializedAsync()
    {
        preview = await LoadPreviewAsync();
    }

    private async Task RequeueAsync()
    {
        isRequeueing = true;

        try
        {
            var successMessage = await ApplyChangeAsync();
            await DialogRef.CloseAsync(DialogResult.Ok(successMessage));
        }
        finally
        {
            isRequeueing = false;
        }
    }

    private async Task CancelAsync()
    {
        await DialogRef.CancelAsync();
    }
}
