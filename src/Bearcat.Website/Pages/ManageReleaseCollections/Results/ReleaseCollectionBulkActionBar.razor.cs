using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;
using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Bearcat.Domain.UseCases.ManageReleaseCollections;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Dto;
using Bearcat.Domain.UseCases.ManageReleaseCollections.ReadModels;
using Bearcat.Domain.UseCases.ManageReleaseCollections.Repositories;
using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using Bearcat.Website.Shared.BulkActions;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleaseCollections.Results;

public partial class ReleaseCollectionBulkActionBar(
    IScopedOperationRunner operationRunner,
    ToastService toastService,
    DialogService dialogService
) : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public SearchResultSelection Selection { get; set; } = null!;

    [Parameter]
    public IReadOnlyList<ReleaseCollectionReadModel> VisibleReleaseCollections { get; set; } = [];

    [Parameter]
    [EditorRequired]
    public ReleaseCollectionSearchQuery SearchQuery { get; set; } = null!;

    [Parameter]
    public int TotalCount { get; set; }

    [Parameter]
    public bool HasActiveFilters { get; set; }

    [Parameter]
    public EventCallback OnSelectionChanged { get; set; }

    [Parameter]
    public EventCallback OnReleaseCollectionsUpdated { get; set; }

    private bool isStartingInitialUploads;

    private IReadOnlyList<int> VisibleReleaseCollectionIds =>
        VisibleReleaseCollections
            .Select(releaseCollection => releaseCollection.ReleaseCollectionId)
            .ToList();

    private string SelectionCountText =>
        Selection.AreAllSearchHitsSelected
            ? L["AllSearchHitsSelectedCount", TotalCount]
            : L["SelectedCount", Selection.Count];

    private bool CanSelectAllSearchHits =>
        !Selection.AreAllSearchHitsSelected && TotalCount > VisibleReleaseCollectionIds.Count;

    private string ScopeDescription
    {
        get
        {
            if (!Selection.AreAllSearchHitsSelected)
            {
                return L[
                    "ReleaseCollectionBulkActionScopeSelectedReleaseCollections",
                    Selection.Count
                ];
            }

            return HasActiveFilters
                ? L["BulkActionScopeAllSearchHits", TotalCount]
                : L["ReleaseCollectionBulkActionScopeAllReleaseCollections", TotalCount];
        }
    }

    private IReadOnlyList<BulkActionMenuEntry> ChangeMenuEntries =>
        [
            BulkActionMenuEntry.CreateAction(
                L["AddLinkCrypter"],
                EventCallback.Factory.Create(this, AddLinkCrypterAsync)
            ),
            BulkActionMenuEntry.CreateAction(
                L["AddImageHoster"],
                EventCallback.Factory.Create(this, AddImageHosterAsync)
            ),
        ];

    private async Task SelectAllOnPageAsync()
    {
        Selection.SelectAll(VisibleReleaseCollectionIds);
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
                    IReleaseCollectionReadRepository,
                    UploadCreationService,
                    InitialUploadCreationResult
                >(
                    async (releaseCollectionReadRepository, uploadCreationService) =>
                    {
                        var releaseCollectionIds =
                            await releaseCollectionReadRepository.GetReleaseCollectionIdsOfSearchAsync(
                                SearchQuery
                            );
                        return await uploadCreationService.CreateMissingInitialUploadsForReleaseCollectionsIgnoringCooldownAsync(
                            releaseCollectionIds
                        );
                    }
                )
                : await operationRunner.RunAsync(
                    (UploadCreationService uploadCreationService) =>
                        uploadCreationService.CreateMissingInitialUploadsForReleaseCollectionsIgnoringCooldownAsync(
                            Selection.SelectedIds
                        )
                );

            InitialUploadCreationToasts.ShowResult(toastService, L, result);
            Selection.Clear();
            await OnReleaseCollectionsUpdated.InvokeAsync();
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
            return L["StartUploadsNowForSelectedReleaseCollectionsConfirmation", Selection.Count];
        }

        return HasActiveFilters
            ? L["StartUploadsNowForAllSearchHitsReleaseCollectionsConfirmation", TotalCount]
            : L["StartUploadsNowForAllReleaseCollectionsConfirmation", TotalCount];
    }

    private async Task DeleteSelectedReleaseCollectionsAsync()
    {
        var selectedReleaseCollections = VisibleReleaseCollections
            .Where(releaseCollection => Selection.IsSelected(releaseCollection.ReleaseCollectionId))
            .ToList();

        var releaseCollectionsWithoutReleases = selectedReleaseCollections
            .Where(releaseCollection => releaseCollection.ReleaseCount == 0)
            .ToList();

        var releaseCollectionsWithReleasesCount =
            selectedReleaseCollections.Count - releaseCollectionsWithoutReleases.Count;

        if (releaseCollectionsWithoutReleases.Count == 0)
        {
            toastService.Error(L["DeleteSelectedReleaseCollectionsAllHaveReleases"]);
            return;
        }

        var result = await dialogService.ConfirmAsync(
            L["DeleteSelectedReleaseCollections"],
            releaseCollectionsWithReleasesCount == 0
                ? L[
                    "DeleteSelectedReleaseCollectionsConfirmation",
                    releaseCollectionsWithoutReleases.Count
                ]
                : L[
                    "DeleteSelectedReleaseCollectionsConfirmationWithSkipped",
                    releaseCollectionsWithoutReleases.Count,
                    releaseCollectionsWithReleasesCount
                ],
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

        foreach (var releaseCollection in releaseCollectionsWithoutReleases)
        {
            await operationRunner.RunAsync(
                (ReleaseCollectionService service) =>
                    service.DeleteAsync(releaseCollection.ReleaseCollectionId)
            );
        }

        toastService.Success(
            L["ReleaseCollectionsDeleted", releaseCollectionsWithoutReleases.Count]
        );

        Selection.Clear();
        await OnReleaseCollectionsUpdated.InvokeAsync();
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
                RequeueReleaseCollectionsAsync
            ),
        };

        var dialog = await dialogService.OpenAsync<PostQueueRequeueDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["PostQueueRequeue"],
                Description = L["ReleaseCollectionPostQueueRequeueDescription"],
                ShowClose = true,
            }
        );

        await CompleteDialogAsync(dialog);
    }

    private async Task<BulkActionPreview> LoadPostQueueRequeuePreviewAsync()
    {
        var preview = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseCollectionPostQueueRequeueService service) =>
                    service.GetPreviewAsync(SearchQuery, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionPostQueueRequeueService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, CancellationToken.None)
            );

        return CreatePostQueueRequeuePreview(preview);
    }

    private BulkActionPreview CreatePostQueueRequeuePreview(
        ReleaseCollectionPostQueueRequeuePreview preview
    )
    {
        return new BulkActionPreview(
            ChangeCount: preview.ReleaseCollectionCountToRequeue,
            Rows:
            [
                BulkActionPreviewRow.CreateChange(
                    L["PostQueueRequeueCount"],
                    preview.ReleaseCollectionCountToRequeue
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["PostQueueRequeueSkippedNeverPosted"],
                    preview.SkippedNeverPostedReleaseCollectionCount
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["PostQueueRequeueSkippedWithoutCompletedUpload"],
                    preview.SkippedWithoutCompletedUploadReleaseCollectionCount
                ),
            ]
        );
    }

    private async Task<string> RequeueReleaseCollectionsAsync()
    {
        var requeuedReleaseCollectionCount = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseCollectionPostQueueRequeueService service) =>
                    service.ExecuteAsync(SearchQuery, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionPostQueueRequeueService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, CancellationToken.None)
            );

        return L["PostQueueRequeuedReleaseCollections", requeuedReleaseCollectionCount];
    }

    private async Task AddLinkCrypterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(LinkCrypterAdditionDialog.ScopeDescription)] = ScopeDescription,
            [nameof(LinkCrypterAdditionDialog.ContainerScopes)] =
                new List<LinkCrypterContainerScope> { LinkCrypterContainerScope.ReleaseCollection },
            [nameof(LinkCrypterAdditionDialog.HosterFilterLabel)] = L[
                "ReleaseCollectionLinkCrypterAdditionHosterFilter"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.HintText)] = L[
                "ReleaseCollectionLinkCrypterAdditionUploadSlotSettingsHint"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.RequeueAffectedEntriesLabel)] = L[
                "ReleaseCollectionBulkActionRequeueAffectedReleaseCollections"
            ].Value,
            [nameof(LinkCrypterAdditionDialog.LoadPreviewAsync)] = new Func<
                LinkCrypterAdditionSettings,
                Task<BulkActionPreview>
            >(LoadLinkCrypterAdditionPreviewAsync),
            [nameof(LinkCrypterAdditionDialog.ApplyChangeAsync)] = new Func<
                LinkCrypterAdditionSettings,
                Task<string>
            >(AddLinkCrypterToReleaseCollectionsAsync),
        };

        var dialog = await dialogService.OpenAsync<LinkCrypterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddLinkCrypter"],
                Description = L["ReleaseCollectionLinkCrypterAdditionDescription"],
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
                (ReleaseCollectionLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return CreateLinkCrypterAdditionPreview(preview);
    }

    private BulkActionPreview CreateLinkCrypterAdditionPreview(
        ReleaseCollectionLinkCrypterAdditionPreview preview
    )
    {
        return new BulkActionPreview(
            ChangeCount: preview.UploadSlotCountToExtend,
            Rows:
            [
                BulkActionPreviewRow.CreateChange(
                    L["ReleaseCollectionLinkCrypterAdditionReleaseCollectionCount"],
                    preview.AffectedReleaseCollectionCount
                ),
                BulkActionPreviewRow.CreateChange(
                    L["ReleaseCollectionLinkCrypterAdditionUploadSlotCount"],
                    preview.UploadSlotCountToExtend
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["ReleaseCollectionLinkCrypterAdditionSkippedAlreadyPresent"],
                    preview.SkippedAlreadyPresentUploadSlotCount
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["ReleaseCollectionLinkCrypterAdditionSkippedVideo"],
                    preview.SkippedVideoUploadConfigCount
                ),
            ]
        );
    }

    private async Task<string> AddLinkCrypterToReleaseCollectionsAsync(
        LinkCrypterAdditionSettings settings
    )
    {
        var request = CreateLinkCrypterAdditionRequest(settings);

        var result = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseCollectionLinkCrypterAdditionService service) =>
                    service.ExecuteAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionLinkCrypterAdditionService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return L[
            "ReleaseCollectionLinkCrypterAdditionApplied",
            result.ExtendedUploadSlotCount,
            result.RequeuedReleaseCollectionCount
        ];
    }

    private static ReleaseCollectionLinkCrypterAdditionRequest CreateLinkCrypterAdditionRequest(
        LinkCrypterAdditionSettings settings
    )
    {
        return new ReleaseCollectionLinkCrypterAdditionRequest(
            LinkCrypterRegistrationId: settings.LinkCrypterRegistrationId,
            Password: settings.Password,
            EnableCaptcha: settings.EnableCaptcha,
            EnableContainerDownload: settings.EnableContainerDownload,
            EnableClickAndLoad: settings.EnableClickAndLoad,
            HosterClassName: settings.HosterClassName,
            RequeueAffectedReleaseCollections: settings.RequeueAffectedEntries
        );
    }

    private async Task AddImageHosterAsync()
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ImageHosterAdditionDialog.ScopeDescription)] = ScopeDescription,
            [nameof(ImageHosterAdditionDialog.ShowUploadContentFields)] = false,
            [nameof(ImageHosterAdditionDialog.HintText)] = L[
                "ReleaseCollectionImageHosterAdditionReleaseTemplatesNotChanged"
            ].Value,
            [nameof(ImageHosterAdditionDialog.RequeueAffectedEntriesLabel)] = L[
                "ReleaseCollectionBulkActionRequeueAffectedReleaseCollections"
            ].Value,
            [nameof(ImageHosterAdditionDialog.LoadPreviewAsync)] = new Func<
                ImageHosterAdditionSettings,
                Task<BulkActionPreview>
            >(LoadImageHosterAdditionPreviewAsync),
            [nameof(ImageHosterAdditionDialog.ApplyChangeAsync)] = new Func<
                ImageHosterAdditionSettings,
                Task<string>
            >(AddImageHosterToReleaseCollectionsAsync),
        };

        var dialog = await dialogService.OpenAsync<ImageHosterAdditionDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["AddImageHoster"],
                Description = L["ReleaseCollectionImageHosterAdditionDescription"],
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
                (ReleaseCollectionImageHosterAdditionService service) =>
                    service.GetPreviewAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionImageHosterAdditionService service) =>
                    service.GetPreviewAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return CreateImageHosterAdditionPreview(preview);
    }

    private BulkActionPreview CreateImageHosterAdditionPreview(
        ReleaseCollectionImageHosterAdditionPreview preview
    )
    {
        return new BulkActionPreview(
            ChangeCount: preview.ReleaseCollectionCountToExtend,
            Rows:
            [
                BulkActionPreviewRow.CreateChange(
                    L["ReleaseCollectionImageHosterAdditionReleaseCollectionCount"],
                    preview.ReleaseCollectionCountToExtend
                ),
                BulkActionPreviewRow.CreateSkipped(
                    L["ImageHosterAdditionSkippedAlreadyPresent"],
                    preview.SkippedAlreadyPresentReleaseCollectionCount
                ),
            ]
        );
    }

    private async Task<string> AddImageHosterToReleaseCollectionsAsync(
        ImageHosterAdditionSettings settings
    )
    {
        var request = CreateImageHosterAdditionRequest(settings);

        var result = Selection.AreAllSearchHitsSelected
            ? await operationRunner.RunAsync(
                (ReleaseCollectionImageHosterAdditionService service) =>
                    service.ExecuteAsync(SearchQuery, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseCollectionImageHosterAdditionService service) =>
                    service.ExecuteAsync(Selection.SelectedIds, request, CancellationToken.None)
            );

        return L[
            "ReleaseCollectionImageHosterAdditionApplied",
            result.AddedImageUploadConfigCount,
            result.RequeuedReleaseCollectionCount
        ];
    }

    private static ReleaseCollectionImageHosterAdditionRequest CreateImageHosterAdditionRequest(
        ImageHosterAdditionSettings settings
    )
    {
        return new ReleaseCollectionImageHosterAdditionRequest(
            ImageHosterRegistrationId: settings.ImageHosterRegistrationId,
            Name: settings.Name,
            RequeueAffectedReleaseCollections: settings.RequeueAffectedEntries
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
        await OnReleaseCollectionsUpdated.InvokeAsync();
    }
}
