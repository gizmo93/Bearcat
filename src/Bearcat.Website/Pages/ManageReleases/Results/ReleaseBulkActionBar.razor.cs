using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.ManageReleaseGroups.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageUploads.OnlineChecks;
using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleaseBulkActionBar(
    IScopedOperationRunner operationRunner,
    ToastService toastService,
    DialogService dialogService
) : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public SearchResultSelection Selection { get; set; } = null!;

    [Parameter]
    public IReadOnlyList<int> VisibleReleaseIds { get; set; } = [];

    [Parameter]
    [EditorRequired]
    public ReleaseSearchQuery SearchQuery { get; set; } = null!;

    [Parameter]
    public int TotalCount { get; set; }

    [Parameter]
    public bool HasActiveFilters { get; set; }

    [Parameter]
    public IReadOnlyList<ReleaseGroupReadModel> ReleaseGroups { get; set; } = [];

    [Parameter]
    public EventCallback OnSelectionChanged { get; set; }

    [Parameter]
    public EventCallback OnReleasesUpdated { get; set; }

    private string SelectionCountText =>
        Selection.AreAllSearchHitsSelected
            ? L["AllSearchHitsSelectedCount", TotalCount]
            : L["SelectedCount", Selection.Count];

    private bool CanSelectAllSearchHits =>
        !Selection.AreAllSearchHitsSelected && TotalCount > VisibleReleaseIds.Count;

    private IReadOnlyList<ReleaseBulkActionMenuEntry> ChangeMenuEntries
    {
        get
        {
            var linkCrypterAdditionEntry = ReleaseBulkActionMenuEntry.CreateAction(
                L["AddLinkCrypter"],
                EventCallback.Factory.Create(this, AddLinkCrypterAsync)
            );

            var imageHosterAdditionEntry = ReleaseBulkActionMenuEntry.CreateAction(
                L["AddImageHoster"],
                EventCallback.Factory.Create(this, AddImageHosterAsync)
            );

            if (Selection.AreAllSearchHitsSelected)
            {
                return [linkCrypterAdditionEntry, imageHosterAdditionEntry];
            }

            return
            [
                ReleaseBulkActionMenuEntry.CreateSubmenu(
                    L["ReleaseGroup"],
                    ReleaseGroupMenuEntries
                ),
                ReleaseBulkActionMenuEntry.CreateSubmenu(
                    L["PrimaryLanguage"],
                    PrimaryLanguageMenuEntries
                ),
                linkCrypterAdditionEntry,
                imageHosterAdditionEntry,
            ];
        }
    }

    private IReadOnlyList<ReleaseBulkActionMenuEntry> ReleaseGroupMenuEntries =>
        ReleaseGroups
            .Select(group =>
                ReleaseBulkActionMenuEntry.CreateAction(
                    group.Name,
                    EventCallback.Factory.Create(this, () =>
                        ApplyReleaseGroupAsync(group.ReleaseGroupId)
                    )
                )
            )
            .ToList();

    private IReadOnlyList<ReleaseBulkActionMenuEntry> PrimaryLanguageMenuEntries =>
        PrimaryLanguageSelectOptions
            .Create(L["NotSet"])
            .Select(option =>
                ReleaseBulkActionMenuEntry.CreateAction(
                    option.Text,
                    EventCallback.Factory.Create(this, () =>
                        ApplyPrimaryLanguageAsync(option.Value)
                    )
                )
            )
            .ToList();

    private async Task SelectAllOnPageAsync()
    {
        Selection.SelectAll(VisibleReleaseIds);
        await OnSelectionChanged.InvokeAsync();
    }

    private async Task SelectAllSearchHitsAsync()
    {
        Selection.SelectAllSearchHits();
        await OnSelectionChanged.InvokeAsync();
    }

    private async Task ClearSelectionAsync()
    {
        Selection.Clear();
        await OnSelectionChanged.InvokeAsync();
    }

    private async Task ApplyReleaseGroupAsync(int releaseGroupId)
    {
        var releaseIds = Selection.SelectedIds;

        await operationRunner.RunAsync(
            (ReleaseService service) => service.UpdateReleaseGroupAsync(releaseIds, releaseGroupId)
        );

        toastService.Success(L["ReleaseGroupChangedForReleases", releaseIds.Count]);
        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task ApplyPrimaryLanguageAsync(string primaryLanguageCode)
    {
        var releaseIds = Selection.SelectedIds;

        await operationRunner.RunAsync(
            (ReleaseService service) =>
                service.UpdatePrimaryLanguageAsync(releaseIds, primaryLanguageCode)
        );

        toastService.Success(L["PrimaryLanguageChangedForReleases", releaseIds.Count]);
        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task CreateManualReuploadsAsync()
    {
        var releaseIds = Selection.SelectedIds;

        var result = await dialogService.ConfirmAsync(
            L["ReuploadNotFullyOnlineHosters"],
            L["ReuploadNotFullyOnlineHostersOfReleasesConfirmation", releaseIds.Count],
            new ConfirmDialogOptions { ConfirmText = L["Reupload"], CancelText = L["Cancel"] }
        );

        if (!result.Confirmed)
        {
            return;
        }

        var createdReuploadCount = await operationRunner.RunAsync(
            (UploadCreationService service) =>
                service.CreateManualReuploadsForReleasesAsync(releaseIds)
        );

        if (createdReuploadCount > 0)
        {
            toastService.Success(L["ManualReuploadsCreated", createdReuploadCount]);
        }
        else
        {
            toastService.Info(L["NoHosterNeedsReupload"]);
        }
        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task RequeueInPostQueueAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ReleasePostQueueRequeueDialog.SelectedReleaseIds)] = Selection.SelectedIds,
            [nameof(ReleasePostQueueRequeueDialog.AllHitsOfSearchQuery)] =
                Selection.AreAllSearchHitsSelected ? SearchQuery : null,
            [nameof(ReleasePostQueueRequeueDialog.AllHitsCount)] = TotalCount,
            [nameof(ReleasePostQueueRequeueDialog.HasActiveFilters)] = HasActiveFilters,
        };

        var dialog = await dialogService.OpenAsync<ReleasePostQueueRequeueDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["PostQueueRequeue"],
                Description = L["PostQueueRequeueDescription"],
                ShowClose = true,
            }
        );

        if (dialog.Cancelled)
        {
            return;
        }

        toastService.Success(L["PostQueueRequeuedReleases", dialog.GetData<int>()]);
        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task AddLinkCrypterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ReleaseLinkCrypterAdditionDialog.SelectedReleaseIds)] = Selection.SelectedIds,
            [nameof(ReleaseLinkCrypterAdditionDialog.AllHitsOfSearchQuery)] =
                Selection.AreAllSearchHitsSelected ? SearchQuery : null,
            [nameof(ReleaseLinkCrypterAdditionDialog.AllHitsCount)] = TotalCount,
            [nameof(ReleaseLinkCrypterAdditionDialog.HasActiveFilters)] = HasActiveFilters,
        };

        var dialog = await dialogService.OpenAsync<ReleaseLinkCrypterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddLinkCrypter"],
                Description = L["ReleaseLinkCrypterAdditionDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
            }
        );

        if (dialog.Cancelled)
        {
            return;
        }

        var result = dialog.GetData<ReleaseLinkCrypterAdditionResult>()!;

        toastService.Success(
            L[
                "ReleaseLinkCrypterAdditionApplied",
                result.AddedUploadConfigLinkCrypterCount,
                result.RequeuedReleaseCount
            ]
        );

        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task AddImageHosterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ReleaseImageHosterAdditionDialog.SelectedReleaseIds)] = Selection.SelectedIds,
            [nameof(ReleaseImageHosterAdditionDialog.AllHitsOfSearchQuery)] =
                Selection.AreAllSearchHitsSelected ? SearchQuery : null,
            [nameof(ReleaseImageHosterAdditionDialog.AllHitsCount)] = TotalCount,
            [nameof(ReleaseImageHosterAdditionDialog.HasActiveFilters)] = HasActiveFilters,
        };

        var dialog = await dialogService.OpenAsync<ReleaseImageHosterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddImageHoster"],
                Description = L["ReleaseImageHosterAdditionDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
            }
        );

        if (dialog.Cancelled)
        {
            return;
        }

        var result = dialog.GetData<ReleaseImageHosterAdditionResult>()!;

        toastService.Success(
            L[
                "ReleaseImageHosterAdditionApplied",
                result.AddedImageUploadConfigCount,
                result.RequeuedReleaseCount
            ]
        );

        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task DeleteSelectedReleasesAsync()
    {
        var releaseIds = Selection.SelectedIds;

        var result = await dialogService.ConfirmAsync(
            L["DeleteSelectedReleases"],
            L["DeleteSelectedReleasesConfirmation", releaseIds.Count],
            new ConfirmDialogOptions
            {
                ConfirmText = L["Delete"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        await operationRunner.RunAsync((ReleaseService service) => service.DeleteAsync(releaseIds));

        toastService.Success(L["ReleasesDeleted", releaseIds.Count]);
        Selection.Clear();
        await OnReleasesUpdated.InvokeAsync();
    }

    private async Task StartOnlineStateCheckAsync()
    {
        var releaseIds = Selection.SelectedIds;
        _ = CheckOnlineStateInBackgroundAsync(releaseIds);

        toastService.Info(L["OnlineStateCheckStartedForReleases", releaseIds.Count]);
        Selection.Clear();
        await OnSelectionChanged.InvokeAsync();
    }

    private async Task CheckOnlineStateInBackgroundAsync(IReadOnlyList<int> releaseIds)
    {
        try
        {
            var checkedUploadCount = await operationRunner.RunAsync(
                (UploadOnlineCheckService service) =>
                    service.CheckOnlineStateOfUploadsOfReleasesNowAsync(releaseIds)
            );

            if (checkedUploadCount > 0)
            {
                toastService.Success(L["OnlineStateCheckedForUploads", checkedUploadCount]);
            }
            else
            {
                toastService.Info(L["NoUploadsToCheckOnlineState"]);
            }

            await OnReleasesUpdated.InvokeAsync();
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
        }
    }
}
