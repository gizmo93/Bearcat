using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue;
using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.ManageReleaseGroups.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.UseCases.ManageUploads.OnlineChecks;
using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using Bearcat.Website.Shared.BulkActions;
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

    private bool isStartingInitialUploads;

    private string SelectionCountText =>
        Selection.AreAllSearchHitsSelected
            ? L["AllSearchHitsSelectedCount", TotalCount]
            : L["SelectedCount", Selection.Count];

    private string ScopeDescription
    {
        get
        {
            if (!Selection.AreAllSearchHitsSelected)
            {
                return L["ReleaseBulkActionScopeSelectedReleases", Selection.Count];
            }

            return HasActiveFilters
                ? L["BulkActionScopeAllSearchHits", TotalCount]
                : L["ReleaseBulkActionScopeAllReleases", TotalCount];
        }
    }

    private bool CanSelectAllSearchHits =>
        !Selection.AreAllSearchHitsSelected && TotalCount > VisibleReleaseIds.Count;

    private IReadOnlyList<BulkActionMenuEntry> ChangeMenuEntries
    {
        get
        {
            var linkCrypterAdditionEntry = BulkActionMenuEntry.CreateAction(
                L["AddLinkCrypter"],
                EventCallback.Factory.Create(this, AddLinkCrypterAsync)
            );

            var imageHosterAdditionEntry = BulkActionMenuEntry.CreateAction(
                L["AddImageHoster"],
                EventCallback.Factory.Create(this, AddImageHosterAsync)
            );

            if (Selection.AreAllSearchHitsSelected)
            {
                return [linkCrypterAdditionEntry, imageHosterAdditionEntry];
            }

            return
            [
                BulkActionMenuEntry.CreateSubmenu(L["ReleaseGroup"], ReleaseGroupMenuEntries),
                BulkActionMenuEntry.CreateSubmenu(L["PrimaryLanguage"], PrimaryLanguageMenuEntries),
                linkCrypterAdditionEntry,
                imageHosterAdditionEntry,
            ];
        }
    }

    private IReadOnlyList<BulkActionMenuEntry> ReleaseGroupMenuEntries =>
        ReleaseGroups
            .Select(group =>
                BulkActionMenuEntry.CreateAction(
                    group.Name,
                    EventCallback.Factory.Create(this, () =>
                        ApplyReleaseGroupAsync(group.ReleaseGroupId)
                    )
                )
            )
            .ToList();

    private IReadOnlyList<BulkActionMenuEntry> PrimaryLanguageMenuEntries =>
        LanguageSelectOptions
            .CreateWithIsoCodeValues(L["NotSet"])
            .Select(option =>
                BulkActionMenuEntry.CreateAction(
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

    private async Task StartInitialUploadsNowAsync()
    {
        if (isStartingInitialUploads)
        {
            return;
        }

        isStartingInitialUploads = true;

        try
        {
            var confirmResult = await dialogService.ConfirmAsync(
                L["StartUploadsNow"],
                GetStartInitialUploadsConfirmation(),
                new ConfirmDialogOptions
                {
                    ConfirmText = L["StartUploadsNow"],
                    CancelText = L["Cancel"],
                }
            );

            if (!confirmResult.Confirmed)
            {
                return;
            }

            var result = Selection.AreAllSearchHitsSelected
                ? await operationRunner.RunAsync<
                    IReleaseReadRepository,
                    UploadCreationService,
                    InitialUploadCreationResult
                >(
                    async (releaseReadRepository, uploadCreationService) =>
                    {
                        var releaseIds = await releaseReadRepository.GetReleaseIdsOfSearchAsync(
                            SearchQuery
                        );
                        return await uploadCreationService.CreateMissingInitialUploadsForReleasesIgnoringCooldownAsync(
                            releaseIds
                        );
                    }
                )
                : await operationRunner.RunAsync(
                    (UploadCreationService uploadCreationService) =>
                        uploadCreationService.CreateMissingInitialUploadsForReleasesIgnoringCooldownAsync(
                            Selection.SelectedIds
                        )
                );

            InitialUploadCreationToasts.ShowResult(toastService, L, result);
            Selection.Clear();
            await OnReleasesUpdated.InvokeAsync();
        }
        finally
        {
            isStartingInitialUploads = false;
        }
    }

    private string GetStartInitialUploadsConfirmation()
    {
        if (!Selection.AreAllSearchHitsSelected)
        {
            return L["StartUploadsNowForSelectedReleasesConfirmation", Selection.Count];
        }

        return HasActiveFilters
            ? L["StartUploadsNowForAllSearchHitsReleasesConfirmation", TotalCount]
            : L["StartUploadsNowForAllReleasesConfirmation", TotalCount];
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
            [nameof(PostQueueRequeueDialog.ScopeDescription)] = ScopeDescription,
            [nameof(PostQueueRequeueDialog.LoadPreviewAsync)] = new Func<Task<BulkActionPreview>>(
                LoadPostQueueRequeuePreviewAsync
            ),
            [nameof(PostQueueRequeueDialog.ApplyChangeAsync)] = new Func<Task<string>>(
                RequeueReleasesAsync
            ),
        };

        var dialog = await dialogService.OpenAsync<PostQueueRequeueDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["PostQueueRequeue"],
                Description = L["PostQueueRequeueDescription"],
                ShowClose = true,
            }
        );

        await CompleteDialogAsync(dialog);
    }

    private async Task<BulkActionPreview> LoadPostQueueRequeuePreviewAsync()
    {
        var preview = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.GetPreviewAsync(SearchQuery, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, CancellationToken.None)
            );

        return CreatePostQueueRequeuePreview(preview);
    }

    private BulkActionPreview CreatePostQueueRequeuePreview(ReleasePostQueueRequeuePreview preview)
    {
        return new BulkActionPreview(
            ChangeCount: preview.ReleaseCountToRequeue,
            Rows:
            [
                BulkActionPreviewRow.CreateChange(
                    L["PostQueueRequeueCount"],
                    preview.ReleaseCountToRequeue
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["PostQueueRequeueSkippedNeverPosted"],
                    preview.SkippedNeverPostedReleaseCount
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["PostQueueRequeueSkippedWithoutCompletedUpload"],
                    preview.SkippedWithoutCompletedUploadReleaseCount
                ),
            ]
        );
    }

    private async Task<string> RequeueReleasesAsync()
    {
        var requeuedReleaseCount = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.ExecuteAsync(SearchQuery, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleasePostQueueRequeueService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, CancellationToken.None)
            );

        return L["PostQueueRequeuedReleases", requeuedReleaseCount];
    }

    private async Task AddLinkCrypterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(LinkCrypterAdditionDialog.ScopeDescription)] = ScopeDescription,
            [nameof(LinkCrypterAdditionDialog.ContainerScopes)] =
                new List<LinkCrypterContainerScope>
                {
                    LinkCrypterContainerScope.Release,
                    LinkCrypterContainerScope.ReleaseAllHosters,
                },
            [nameof(LinkCrypterAdditionDialog.HosterFilterLabel)] = L[
                "ReleaseLinkCrypterAdditionHosterFilter"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.HintText)] = L[
                "ReleaseLinkCrypterAdditionReleaseTemplatesNotChanged"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.RequeueAffectedEntriesLabel)] = L[
                "ReleaseBulkActionRequeueAffectedReleases"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.LoadPreviewAsync)] = new Func<
                LinkCrypterAdditionSettings,
                Task<BulkActionPreview>
            >(LoadLinkCrypterAdditionPreviewAsync),
            [nameof(LinkCrypterAdditionDialog.ApplyChangeAsync)] = new Func<
                LinkCrypterAdditionSettings,
                Task<string>
            >(AddLinkCrypterToReleasesAsync),
        };

        var dialog = await dialogService.OpenAsync<LinkCrypterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddLinkCrypter"],
                Description = L["ReleaseLinkCrypterAdditionDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
            }
        );

        await CompleteDialogAsync(dialog);
    }

    private async Task<BulkActionPreview> LoadLinkCrypterAdditionPreviewAsync(
        LinkCrypterAdditionSettings settings
    )
    {
        var request = CreateLinkCrypterAdditionRequest(settings);

        var preview = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return CreateLinkCrypterAdditionPreview(preview, settings.ContainerScope);
    }

    private BulkActionPreview CreateLinkCrypterAdditionPreview(
        ReleaseLinkCrypterAdditionPreview preview,
        LinkCrypterContainerScope containerScope
    )
    {
        var rows = new List<BulkActionPreviewRow>
        {
            BulkActionPreviewRow.CreateChange(
                L["ReleaseLinkCrypterAdditionReleaseCount"],
                preview.AffectedReleaseCount
            ),
            BulkActionPreviewRow.CreateChange(
                L["ReleaseLinkCrypterAdditionUploadConfigCount"],
                preview.UploadConfigCountToExtend
            ),
            BulkActionPreviewRow.CreateSkipped(
                L["ReleaseLinkCrypterAdditionSkippedVideo"],
                preview.SkippedVideoUploadConfigCount
            ),
            BulkActionPreviewRow.CreateSkipped(
                L["ReleaseLinkCrypterAdditionSkippedCollectionSlot"],
                preview.SkippedCollectionSlotUploadConfigCount
            ),
            BulkActionPreviewRow.CreateSkipped(
                L["ReleaseLinkCrypterAdditionSkippedAlreadyPresent"],
                preview.SkippedAlreadyPresentUploadConfigCount
            ),
        };

        if (containerScope == LinkCrypterContainerScope.ReleaseAllHosters)
        {
            rows.Add(
                BulkActionPreviewRow.CreateSkipped(
                    L["ReleaseLinkCrypterAdditionSkippedDifferentSettings"],
                    preview.SkippedDifferentSettingsUploadConfigCount
                )
            );
        }

        return new BulkActionPreview(ChangeCount: preview.UploadConfigCountToExtend, Rows: rows);
    }

    private async Task<string> AddLinkCrypterToReleasesAsync(LinkCrypterAdditionSettings settings)
    {
        var request = CreateLinkCrypterAdditionRequest(settings);

        var result = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.ExecuteAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return L[
            "ReleaseLinkCrypterAdditionApplied",
            result.AddedUploadConfigLinkCrypterCount,
            result.RequeuedReleaseCount
        ];
    }

    private static ReleaseLinkCrypterAdditionRequest CreateLinkCrypterAdditionRequest(
        LinkCrypterAdditionSettings settings
    )
    {
        return new ReleaseLinkCrypterAdditionRequest(
            LinkCrypterRegistrationId: settings.LinkCrypterRegistrationId,
            ContainerScope: settings.ContainerScope,
            Password: settings.Password,
            EnableCaptcha: settings.EnableCaptcha,
            EnableContainerDownload: settings.EnableContainerDownload,
            EnableClickAndLoad: settings.EnableClickAndLoad,
            HosterClassName: settings.HosterClassName,
            RequeueAffectedReleases: settings.RequeueAffectedEntries
        );
    }

    private async Task AddImageHosterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ImageHosterAdditionDialog.ScopeDescription)] = ScopeDescription,
            [nameof(ImageHosterAdditionDialog.HintText)] = L[
                "ReleaseImageHosterAdditionReleaseTemplatesNotChanged"
            ].Value,
            [nameof(ImageHosterAdditionDialog.RequeueAffectedEntriesLabel)] = L[
                "ReleaseBulkActionRequeueAffectedReleases"
            ].Value,
            [nameof(ImageHosterAdditionDialog.LoadPreviewAsync)] = new Func<
                ImageHosterAdditionSettings,
                Task<BulkActionPreview>
            >(LoadImageHosterAdditionPreviewAsync),
            [nameof(ImageHosterAdditionDialog.ApplyChangeAsync)] = new Func<
                ImageHosterAdditionSettings,
                Task<string>
            >(AddImageHosterToReleasesAsync),
        };

        var dialog = await dialogService.OpenAsync<ImageHosterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddImageHoster"],
                Description = L["ReleaseImageHosterAdditionDescription"],
                Size = DialogSize.Large,
                ShowClose = true,
            }
        );

        await CompleteDialogAsync(dialog);
    }

    private async Task<BulkActionPreview> LoadImageHosterAdditionPreviewAsync(
        ImageHosterAdditionSettings settings
    )
    {
        var request = CreateImageHosterAdditionRequest(settings);

        var preview = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.GetPreviewAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return CreateImageHosterAdditionPreview(preview);
    }

    private BulkActionPreview CreateImageHosterAdditionPreview(
        ReleaseImageHosterAdditionPreview preview
    )
    {
        return new BulkActionPreview(
            ChangeCount: preview.ReleaseCountToExtend,
            Rows:
            [
                BulkActionPreviewRow.CreateChange(
                    L["ReleaseImageHosterAdditionReleaseCount"],
                    preview.ReleaseCountToExtend
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["ImageHosterAdditionSkippedAlreadyPresent"],
                    preview.SkippedAlreadyPresentReleaseCount
                ),
            ]
        );
    }

    private async Task<string> AddImageHosterToReleasesAsync(ImageHosterAdditionSettings settings)
    {
        var request = CreateImageHosterAdditionRequest(settings);

        var result = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.ExecuteAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return L[
            "ReleaseImageHosterAdditionApplied",
            result.AddedImageUploadConfigCount,
            result.RequeuedReleaseCount
        ];
    }

    private static ReleaseImageHosterAdditionRequest CreateImageHosterAdditionRequest(
        ImageHosterAdditionSettings settings
    )
    {
        return new ReleaseImageHosterAdditionRequest(
            ImageHosterRegistrationId: settings.ImageHosterRegistrationId,
            Name: settings.Name,
            UploadCover: settings.UploadCover,
            UploadScreenshots: settings.UploadScreenshots,
            UploadScreenshotGrid: settings.UploadScreenshotGrid,
            RequeueAffectedReleases: settings.RequeueAffectedEntries
        );
    }

    private async Task CompleteDialogAsync(DialogResult dialog)
    {
        if (dialog.Cancelled)
        {
            return;
        }

        toastService.Success(dialog.GetData<string>()!);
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
