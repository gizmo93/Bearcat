using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Website.ScopedOperations;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleasePostQueueRequeueDialog(IScopedOperationRunner operationRunner)
    : ComponentBase
{
    [Parameter]
    public IReadOnlyList<int> SelectedReleaseIds { get; set; } = [];

    [Parameter]
    public ReleaseSearchQuery? AllHitsOfSearchQuery { get; set; }

    [Parameter]
    public int AllHitsCount { get; set; }

    [Parameter]
    public bool HasActiveFilters { get; set; }

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private ReleasePostQueueRequeuePreview? preview;
    private bool isRequeueing;

    private bool CanRequeue => preview is { ReleaseCountToRequeue: > 0 } && !isRequeueing;

    private string ScopeText
    {
        get
        {
            if (AllHitsOfSearchQuery is null)
            {
                return L["PostQueueRequeueScopeSelectedReleases", SelectedReleaseIds.Count];
            }

            return HasActiveFilters
                ? L["PostQueueRequeueScopeAllSearchHits", AllHitsCount]
                : L["PostQueueRequeueScopeAllReleases", AllHitsCount];
        }
    }

    protected override async Task OnInitializedAsync()
    {
        preview = AllHitsOfSearchQuery is { } query
            ? await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.GetPreviewAsync(query, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.GetPreviewAsync(SelectedReleaseIds, CancellationToken.None)
            );
    }

    private async Task RequeueAsync()
    {
        isRequeueing = true;

        try
        {
            var requeuedReleaseCount = AllHitsOfSearchQuery is { } query
                ? await operationRunner.RunAsync(
                    (ReleasePostQueueRequeueService service) =>
                        service.ExecuteAsync(query, CancellationToken.None)
                )
                : await operationRunner.RunAsync(
                    (ReleasePostQueueRequeueService service) =>
                        service.ExecuteAsync(SelectedReleaseIds, CancellationToken.None)
                );

            await DialogRef.CloseAsync(DialogResult.Ok(requeuedReleaseCount));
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
