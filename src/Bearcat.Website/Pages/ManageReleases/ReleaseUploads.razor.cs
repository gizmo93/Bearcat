using System.Globalization;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.UseCases.ManageUploadConfigs.ReadModels;
using Bearcat.Domain.UseCases.ManageUploadConfigs.Repositories;
using Bearcat.Domain.UseCases.ManageUploads;
using Bearcat.Domain.UseCases.ManageUploads.Exceptions;
using Bearcat.Domain.UseCases.ManageUploads.OnlineChecks;
using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Formatting;
using Bearcat.Website.Localization;
using Bearcat.Website.Pages.ManageReleases.UploadHistory;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Website.Pages.ManageReleases;

public partial class ReleaseUploads(
    DialogService dialogService,
    IScopedOperationRunner operationRunner,
    ToastService toastService,
    TimeProvider timeProvider
) : ComponentBase, IReloadableComponent
{
    [Parameter]
    [EditorRequired]
    public int ReleaseId { get; set; }

    [Parameter]
    public int? InitialUploadConfigId { get; set; }

    private readonly int[] pageSizes = [10, 20, 50, 100];
    private IReadOnlyList<ReleaseUploadReadModel> uploads = [];
    private IReadOnlyList<UploadConfigReadModel> uploadConfigs = [];
    private int totalCount;
    private int pageIndex;
    private int pageSize = 20;
    private int selectedUploadConfigId;
    private int? appliedInitialUploadConfigId;
    private bool isLoading = true;

    private int CurrentPage => totalCount == 0 ? 1 : pageIndex + 1;
    private int TotalPages => Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));
    private int FirstResult => totalCount == 0 ? 0 : pageIndex * pageSize + 1;
    private int LastResult => Math.Min(totalCount, (pageIndex + 1) * pageSize);

    private IEnumerable<SelectOption<int>> PageSizeOptions =>
        pageSizes.Select(size => new SelectOption<int>(
            size,
            size.ToString(CultureInfo.CurrentCulture)
        ));

    private IEnumerable<SelectOption<int>> UploadConfigOptions =>
        new[] { new SelectOption<int>(0, L["AllUploadConfigs"]) }.Concat(
            uploadConfigs.Select(config => new SelectOption<int>(
                config.UploadConfigId,
                config.Name
            ))
        );

    protected override async Task OnInitializedAsync()
    {
        uploadConfigs = await operationRunner.RunAsync(
            (IUploadConfigReadRepository repository) => repository.GetUploadConfigsAsync(ReleaseId)
        );
        ApplyInitialUploadConfigFilter();
        await RefreshUploadsAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        if (uploadConfigs.Count == 0)
        {
            return;
        }

        if (appliedInitialUploadConfigId == InitialUploadConfigId)
        {
            return;
        }

        ApplyInitialUploadConfigFilter();

        if (uploadConfigs.Count > 0)
        {
            pageIndex = 0;
            await RefreshUploadsAsync();
        }
    }

    public async Task ReloadAsync()
    {
        await RefreshUploadsAsync();
        StateHasChanged();
    }

    private async Task RefreshUploadsAsync()
    {
        isLoading = true;

        try
        {
            var result = await operationRunner.RunAsync(
                (IReleaseReadRepository repository) =>
                    repository.SearchUploadsAsync(
                        new ReleaseUploadSearchQuery(
                            ReleaseId,
                            selectedUploadConfigId == 0 ? null : selectedUploadConfigId,
                            pageIndex,
                            pageSize
                        )
                    )
            );

            uploads = result.Items;
            totalCount = result.TotalCount;
            pageIndex = result.PageIndex;
            pageSize = result.PageSize;

            if (totalCount > 0 && pageIndex >= TotalPages)
            {
                pageIndex = TotalPages - 1;
                await RefreshUploadsAsync();
            }
        }
        finally
        {
            isLoading = false;
        }
    }

    private async Task ShowLinksDialogAsync(
        ReleaseUploadReadModel upload,
        bool onlyErrorsInitially = false
    )
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(UploadLinksDialog.ReleaseId)] = ReleaseId,
            [nameof(UploadLinksDialog.UploadId)] = upload.UploadId,
            [nameof(UploadLinksDialog.UploadConfigName)] = upload.UploadConfigName,
            [nameof(UploadLinksDialog.OnlyErrorsInitially)] = onlyErrorsInitially,
        };

        await dialogService.OpenAsync<UploadLinksDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["UploadLinksTitle", upload.UploadId],
                Description = L["UploadLinksDialogDescription", upload.UploadConfigName],
                Size = DialogSize.Full,
                ShowClose = true,
            }
        );
    }

    private async Task ShowContainerLinksDialogAsync(ReleaseUploadReadModel upload)
    {
        var parameters = new Dictionary<string, object?>
        {
            [nameof(UploadContainerLinksDialog.ReleaseId)] = ReleaseId,
            [nameof(UploadContainerLinksDialog.UploadId)] = upload.UploadId,
            [nameof(UploadContainerLinksDialog.UploadConfigName)] = upload.UploadConfigName,
        };

        await dialogService.OpenAsync<UploadContainerLinksDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["ContainerLinksTitle", upload.UploadId],
                Description = L["ContainerLinksDialogDescription", upload.UploadConfigName],
                Size = DialogSize.ExtraLarge,
                ShowClose = true,
            }
        );
    }

    private async Task CheckOnlineStateNowAsync(ReleaseUploadReadModel upload)
    {
        var checkedNow = await operationRunner.RunAsync(
            (UploadOnlineCheckService service) =>
                service.CheckOnlineStateOfUploadNowAsync(upload.UploadId)
        );

        if (checkedNow)
        {
            toastService.Success(L["OnlineStateChecked", upload.UploadId]);
        }
        else
        {
            toastService.Error(L["OnlineStateCheckNotAvailable", upload.UploadId]);
        }

        await RefreshUploadsAsync();
    }

    private async Task SetUploadOfflineAsync(ReleaseUploadReadModel upload)
    {
        var result = await dialogService.ConfirmAsync(
            L["SetUploadOffline"],
            L["SetUploadOfflineConfirmation", upload.UploadId],
            new ConfirmDialogOptions
            {
                ConfirmText = L["SetUploadOffline"],
                CancelText = L["Cancel"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        var setOffline = await operationRunner.RunAsync(
            (UploadStateService service) => service.SetUploadOfflineAsync(upload.UploadId)
        );

        if (setOffline)
        {
            toastService.Success(L["UploadSetOffline", upload.UploadId]);
        }
        else
        {
            toastService.Error(L["UploadSetOfflineNotAvailable", upload.UploadId]);
        }

        await RefreshUploadsAsync();
    }

    private async Task CreateManualReuploadAsync(ReleaseUploadReadModel upload)
    {
        await operationRunner.RunAsync(
            (UploadCreationService service) => service.CreateManualReuploadAsync(upload.UploadId)
        );
        toastService.Success(
            IsRetryOfUnfinishedUpload(upload)
                ? L["UploadRetryCreated", upload.UploadId]
                : L["ManualReuploadCreated", upload.UploadId]
        );
        await RefreshUploadsAsync();
    }

    private async Task ToggleUploadPrioritizationAsync(ReleaseUploadReadModel upload)
    {
        if (IsPrioritizationShown(upload))
        {
            await RemoveUploadPrioritizationAsync(upload);
        }
        else
        {
            await PrioritizeUploadAsync(upload);
        }

        await RefreshUploadsAsync();
    }

    private async Task PrioritizeUploadAsync(ReleaseUploadReadModel upload)
    {
        try
        {
            await operationRunner.RunAsync(
                (UploadStateService service) => service.PrioritizeUploadAsync(upload.UploadId)
            );

            toastService.Success(L["UploadPrioritized", upload.UploadId]);
        }
        catch (InvalidUploadStateException)
        {
            toastService.Error(L["UploadPrioritizationNotAvailable", upload.UploadId]);
        }
    }

    private async Task RemoveUploadPrioritizationAsync(ReleaseUploadReadModel upload)
    {
        await operationRunner.RunAsync(
            (UploadStateService service) => service.RemoveUploadPrioritizationAsync(upload.UploadId)
        );

        toastService.Success(L["UploadPrioritizationRemoved", upload.UploadId]);
    }

    private async Task CancelUploadAsync(ReleaseUploadReadModel upload)
    {
        var result = await dialogService.ConfirmAsync(
            L["CancelUpload"],
            L["CancelUploadConfirmation", upload.UploadId],
            new ConfirmDialogOptions
            {
                ConfirmText = L["CancelUpload"],
                CancelText = L["Close"],
                Destructive = true,
            }
        );

        if (!result.Confirmed)
        {
            return;
        }

        var cancellationRequested = await operationRunner.RunAsync(
            (UploadStateService service) => service.CancelUploadAsync(upload.UploadId)
        );

        if (cancellationRequested)
        {
            toastService.Success(L["UploadCancellationRequested", upload.UploadId]);
        }
        else
        {
            toastService.Error(L["UploadCancellationNotAvailable", upload.UploadId]);
        }

        await RefreshUploadsAsync();
    }

    private async Task ResumeUploadAsync(ReleaseUploadReadModel upload)
    {
        var resumed = await operationRunner.RunAsync(
            (UploadStateService service) => service.ResumeUploadAsync(upload.UploadId)
        );

        if (resumed)
        {
            toastService.Success(L["UploadResumed", upload.UploadId]);
        }
        else
        {
            toastService.Error(L["UploadResumeNotAvailable", upload.UploadId]);
        }

        await RefreshUploadsAsync();
    }

    private async Task DeleteUploadAsync(ReleaseUploadReadModel upload)
    {
        var result = await dialogService.ConfirmAsync(
            L["DeleteUpload"],
            L["DeleteUploadConfirmation", upload.UploadId],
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

        var deleted = await operationRunner.RunAsync(
            (UploadStateService service) => service.DeleteUploadAsync(upload.UploadId)
        );

        if (deleted)
        {
            toastService.Success(L["UploadDeleted", upload.UploadId]);
        }
        else
        {
            toastService.Error(L["UploadDeleteNotAvailable", upload.UploadId]);
        }

        await RefreshUploadsAsync();
    }

    private async Task GoToPageAsync(int page)
    {
        pageIndex = page - 1;
        await RefreshUploadsAsync();
    }

    private async Task OnPageSizeChangedAsync()
    {
        pageIndex = 0;
        await RefreshUploadsAsync();
    }

    private async Task OnUploadConfigFilterChangedAsync()
    {
        pageIndex = 0;
        await RefreshUploadsAsync();
    }

    private void ApplyInitialUploadConfigFilter()
    {
        appliedInitialUploadConfigId = InitialUploadConfigId;
        selectedUploadConfigId = InitialUploadConfigId ?? 0;
    }

    private string HumanizeTimestamp(DateTime value) => timeProvider.Humanize(value);

    private static string FormatTimestamp(DateTime value) =>
        value.ToString("g", CultureInfo.CurrentCulture);

    private string FormatAbsoluteTimestamp(ReleaseUploadReadModel upload) =>
        upload.UploadedAt is { } uploadedAt
            ? FormatTimestamp(uploadedAt)
            : $"{L["CreatedAt"]} {FormatTimestamp(upload.CreatedAt)}";

    private string FormatLinkCount(int linkCount) =>
        linkCount == 1 ? L["UploadHistoryLinkCountOne"] : L["UploadHistoryLinkCount", linkCount];

    private string FormatContainerCount(int containerCount) =>
        containerCount == 1
            ? L["UploadHistoryContainerCountOne"]
            : L["UploadHistoryContainerCount", containerCount];

    private string GetHosterAccountName(ReleaseUploadReadModel upload) =>
        L.FormatUploadHosterAccount(upload.HosterRegistrationName, upload.HosterAccountPoolName);

    private bool IsHosterAccountNameShown(ReleaseUploadReadModel upload) =>
        !string.Equals(
            upload.UploadConfigName,
            GetHosterAccountName(upload),
            StringComparison.OrdinalIgnoreCase
        );

    private static string GetMarkerClass(UploadHistoryMarkerKind markerKind) =>
        markerKind switch
        {
            UploadHistoryMarkerKind.InProgress => "bearcat-upload-history-marker-in-progress",
            UploadHistoryMarkerKind.Online => "bearcat-upload-history-marker-online",
            UploadHistoryMarkerKind.PartiallyOnline =>
                "bearcat-upload-history-marker-partially-online",
            UploadHistoryMarkerKind.Offline => "bearcat-upload-history-marker-offline",
            UploadHistoryMarkerKind.Unknown => "bearcat-upload-history-marker-unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(markerKind), markerKind, null),
        };

    private static string GetMarkerIconName(UploadHistoryMarkerKind markerKind) =>
        markerKind switch
        {
            UploadHistoryMarkerKind.InProgress => "loader-circle",
            UploadHistoryMarkerKind.Online => "check",
            UploadHistoryMarkerKind.PartiallyOnline => "minus",
            UploadHistoryMarkerKind.Offline => "x",
            UploadHistoryMarkerKind.Unknown => "history",
            _ => throw new ArgumentOutOfRangeException(nameof(markerKind), markerKind, null),
        };

    private static bool CanCheckOnlineStateNow(ReleaseUploadReadModel upload) =>
        upload
            is {
                UploadState: UploadState.Completed,
                LinkCount: > 0,
                HosterHasUnreadableSecrets: false,
            };

    private static bool CanSetUploadOffline(ReleaseUploadReadModel upload) =>
        upload.OnlineState is OnlineState.Online or OnlineState.PartiallyOnline;

    private static bool IsRetryOfUnfinishedUpload(ReleaseUploadReadModel upload) =>
        upload.UploadState is UploadState.Failed or UploadState.Canceled;

    private static bool CanCreateManualReupload(ReleaseUploadReadModel upload) =>
        upload.CanCreateReupload;

    private static bool IsPrioritizationShown(ReleaseUploadReadModel upload) =>
        upload.PrioritizedAt is not null && upload.CanBePrioritized;

    private static bool CanCancelUpload(ReleaseUploadReadModel upload) =>
        upload.UploadState is UploadState.Pending or UploadState.Uploading;

    private static bool CanResumeUpload(ReleaseUploadReadModel upload) =>
        upload.UploadState is UploadState.Canceled;

    private static bool CanDeleteUpload(ReleaseUploadReadModel upload) =>
        upload.UploadState
            is UploadState.Pending
                or UploadState.Completed
                or UploadState.Failed
                or UploadState.Canceled;
}
