using System.Globalization;
using Bearcat.Abstractions.ImageHoster.Results;
using Bearcat.Domain.UseCases.ManageReleases;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Repositories;
using Bearcat.Domain.UseCases.ManageUploads.OnlineChecks;
using Bearcat.Domain.UseCases.ManageUploads.UploadCreation;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Formatting;
using Bearcat.Website.Pages.ManageReleases.DetailTabs;
using Bearcat.Website.Pages.ManageReleases.Overview;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Website.Pages.ManageReleases;

public partial class ReleaseOverview(
    ToastService toastService,
    DialogService dialogService,
    IScopedOperationRunner operationRunner,
    IJSRuntime jsRuntime,
    NavigationManager navigationManager,
    TimeProvider timeProvider
) : ComponentBase, IReloadableComponent
{
    [Parameter]
    [EditorRequired]
    public int ReleaseId { get; set; }

    [Parameter]
    [EditorRequired]
    public string ReleaseName { get; set; } = null!;

    [Parameter]
    public string? ReleaseFolderPath { get; set; }

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<ReleaseOverviewUploadReadModel> Uploads { get; set; } = [];

    [Parameter]
    public EventCallback OnRefreshRequested { get; set; }

    private IReadOnlyList<ReleaseOverviewImageUploadReadModel> overviewImageUploads = [];
    private ReleaseOverviewSummary summary = null!;
    private IReadOnlyList<LinkCrypterContainerUrls> containerUrlsByLinkCrypter = [];
    private readonly HashSet<int> expandedUploadConfigIds = [];
    private ReleaseNfoReadModel? releaseNfo;
    private string? nfoContent;
    private bool hasLocalNfo;
    private bool isLoading;
    private int? loadedReleaseId;
    private string? loadedReleaseFolderPath;
    private bool CanCopyNfo => !isLoading && !string.IsNullOrEmpty(nfoContent);
    private bool CanSaveNfoFile =>
        !isLoading
        && releaseNfo is not null
        && !hasLocalNfo
        && !string.IsNullOrWhiteSpace(ReleaseFolderPath);

    protected override async Task OnParametersSetAsync()
    {
        summary = ReleaseOverviewSummaryService.BuildReleaseOverviewSummary(Uploads);
        containerUrlsByLinkCrypter = ReleaseOverviewSummaryService.GroupContainerUrlsByLinkCrypter(
            Uploads
        );

        if (
            loadedReleaseId != ReleaseId
            || !string.Equals(loadedReleaseFolderPath, ReleaseFolderPath, StringComparison.Ordinal)
        )
        {
            await LoadImageUploadsAndNfoAsync();
        }
    }

    private async Task LoadImageUploadsAndNfoAsync()
    {
        isLoading = true;

        try
        {
            await operationRunner.RunAsync<IReleaseReadRepository>(async repository =>
            {
                releaseNfo = null;
                nfoContent = null;
                hasLocalNfo = false;

                overviewImageUploads = await repository.GetReleaseOverviewImageUploadsAsync(
                    ReleaseId
                );
                releaseNfo = await repository.GetReleaseNfoAsync(ReleaseId);
                nfoContent = releaseNfo?.Content;
                hasLocalNfo = ReleaseNfoService.HasLocalNfo(ReleaseFolderPath);
                loadedReleaseId = ReleaseId;
                loadedReleaseFolderPath = ReleaseFolderPath;
            });
        }
        finally
        {
            isLoading = false;
        }
    }

    public async Task ReloadAsync()
    {
        await LoadImageUploadsAndNfoAsync();
        StateHasChanged();
    }

    private async Task RefreshAsync()
    {
        isLoading = true;
        await OnRefreshRequested.InvokeAsync();
        await LoadImageUploadsAndNfoAsync();
    }

    private async Task RetryUploadAsync(ReleaseOverviewUploadReadModel upload)
    {
        var uploadId = upload.UploadId!.Value;

        await operationRunner.RunAsync(
            (UploadCreationService service) => service.CreateManualReuploadAsync(uploadId)
        );
        toastService.Success(L["UploadRetryCreated", uploadId]);
        await RefreshAsync();
    }

    private async Task CreateManualReuploadsAsync()
    {
        var result = await dialogService.ConfirmAsync(
            L["ReuploadNotFullyOnlineHosters"],
            L["ReuploadNotFullyOnlineHostersOfReleaseConfirmation"],
            new ConfirmDialogOptions { ConfirmText = L["Reupload"], CancelText = L["Cancel"] }
        );

        if (!result.Confirmed)
        {
            return;
        }

        var createdReuploadCount = await operationRunner.RunAsync(
            (UploadCreationService service) =>
                service.CreateManualReuploadsForReleasesAsync([ReleaseId])
        );

        if (createdReuploadCount > 0)
        {
            toastService.Success(L["ManualReuploadsCreated", createdReuploadCount]);
        }
        else
        {
            toastService.Info(L["NoHosterNeedsReupload"]);
        }

        await RefreshAsync();
    }

    private void StartOnlineStateCheck()
    {
        isLoading = true;
        _ = CheckOnlineStateInBackgroundAsync();
    }

    private async Task CheckOnlineStateInBackgroundAsync()
    {
        try
        {
            var checkedUploadCount = await operationRunner.RunAsync(
                (UploadOnlineCheckService service) =>
                    service.CheckOnlineStateOfUploadsOfReleasesNowAsync([ReleaseId])
            );

            if (checkedUploadCount > 0)
            {
                toastService.Success(L["OnlineStateCheckedForUploads", checkedUploadCount]);
            }
            else
            {
                toastService.Info(L["NoUploadsToCheckOnlineState"]);
            }

            await RefreshAsync();
            StateHasChanged();
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
        }
    }

    private async Task SaveNfoFileAsync()
    {
        if (releaseNfo is null)
        {
            return;
        }

        try
        {
            var result = await ReleaseNfoService.SaveNfoFileAsync(
                ReleaseFolderPath,
                releaseNfo.FileName,
                ReleaseName,
                releaseNfo.Content
            );

            switch (result)
            {
                case ReleaseNfoFileSaveResult.Saved:
                    hasLocalNfo = true;
                    toastService.Success(L["NfoFileSaved", releaseNfo.FileName]);
                    break;
                case ReleaseNfoFileSaveResult.AlreadyExists:
                    hasLocalNfo = true;
                    toastService.Error(L["NfoFileAlreadyExists"]);
                    break;
                case ReleaseNfoFileSaveResult.ReleaseFolderMissing:
                    toastService.Error(L["ReleaseFolderMissing"]);
                    break;
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            toastService.Error(L["NfoFileSaveFailed", exception.Message]);
        }
    }

    private async Task CopyTextAsync(string text)
    {
        try
        {
            var result = await jsRuntime.InvokeAsync<bool?>("bearcat.takeCopyResult");
            var copied = result ?? await jsRuntime.InvokeAsync<bool>("bearcat.copyText", text);

            if (copied)
            {
                toastService.Success(L["Copied"]);
            }
            else
            {
                toastService.Error(L["CopyFailed"]);
            }
        }
        catch (JSException)
        {
            toastService.Error(L["CopyFailed"]);
        }
    }

    private async Task ShowLinksDialogAsync(
        ReleaseOverviewUploadReadModel upload,
        bool onlyErrorsInitially = false
    )
    {
        if (upload.UploadId is null)
        {
            return;
        }

        var parameters = new Dictionary<string, object?>
        {
            [nameof(UploadLinksDialog.ReleaseId)] = ReleaseId,
            [nameof(UploadLinksDialog.UploadId)] = upload.UploadId.Value,
            [nameof(UploadLinksDialog.UploadConfigName)] = upload.UploadConfigName,
            [nameof(UploadLinksDialog.OnlyErrorsInitially)] = onlyErrorsInitially,
        };

        await dialogService.OpenAsync<UploadLinksDialog>(
            parameters,
            new DialogOpenOptions
            {
                Title = L["UploadLinksTitle", upload.UploadId.Value],
                Description = L["UploadLinksDialogDescription", upload.UploadConfigName],
                Size = DialogSize.Full,
                ShowClose = true,
            }
        );
    }

    private static BadgeVariant GetContainerVariant(LinkCrypterContainerState state) =>
        state switch
        {
            LinkCrypterContainerState.Created => BadgeVariant.Secondary,
            LinkCrypterContainerState.CreationFailed => BadgeVariant.Destructive,
            LinkCrypterContainerState.UpdateFailed => BadgeVariant.Destructive,
            _ => BadgeVariant.Outline,
        };

    private void ToggleDetails(int uploadConfigId)
    {
        if (!expandedUploadConfigIds.Remove(uploadConfigId))
        {
            expandedUploadConfigIds.Add(uploadConfigId);
        }
    }

    private void NavigateToUploadsView(int uploadConfigId, string view) =>
        navigationManager.NavigateTo(
            navigationManager.GetUriWithQueryParameters(
                new Dictionary<string, object?>
                {
                    ["tab"] = ReleaseDetailTab.Uploads,
                    ["view"] = view,
                    ["uploadConfigId"] = uploadConfigId,
                }
            )
        );

    private string HumanizeTimestamp(DateTime value) => timeProvider.Humanize(value);

    private static string FormatTimestamp(DateTime value) =>
        value.ToString("g", CultureInfo.CurrentCulture);

    private static string JoinLines(IReadOnlyList<string> lines) =>
        string.Join(Environment.NewLine, lines);

    private static bool IsHosterNameShown(ReleaseOverviewUploadReadModel upload) =>
        !string.Equals(
            upload.UploadConfigName,
            upload.UploadTargetName,
            StringComparison.OrdinalIgnoreCase
        );

    private static bool IsImageHosterNameShown(ReleaseOverviewImageUploadReadModel imageUpload) =>
        !string.Equals(
            imageUpload.ImageUploadConfigName,
            imageUpload.ImageHosterRegistrationName,
            StringComparison.OrdinalIgnoreCase
        );

    private static string GetOnlineSegmentClass(OnlineState? onlineState) =>
        onlineState switch
        {
            OnlineState.Online => "bearcat-overview-online-segment-online",
            OnlineState.Offline => "bearcat-overview-online-segment-offline",
            OnlineState.PartiallyOnline => "bearcat-overview-online-segment-partially-online",
            _ => "bearcat-overview-online-segment-unknown",
        };

    private static string? GetThumbnailUrl(ReleaseOverviewImageUploadReadModel imageUpload)
    {
        if (!imageUpload.UploadCover)
        {
            return imageUpload
                .ScreenshotImageUploads.FirstOrDefault(screenshot =>
                    screenshot.PreviewUrl is not null
                )
                ?.PreviewUrl;
        }

        return (
            imageUpload.ImageUrls.FirstOrDefault(url => url.ImageSize == ImageSize.Thumbnail)
            ?? imageUpload.ImageUrls.FirstOrDefault()
        )?.Url;
    }

    private static List<ReleaseOverviewScreenshotImageUploadReadModel> GetUploadedScreenshots(
        ReleaseOverviewImageUploadReadModel imageUpload,
        ReleaseScreenshotKind kind
    )
    {
        return imageUpload
            .ScreenshotImageUploads.Where(screenshot =>
                screenshot.Kind == kind && screenshot.FullUrl is not null
            )
            .ToList();
    }

    private static UploadState? GetScreenshotUploadProblemState(
        ReleaseOverviewImageUploadReadModel imageUpload
    )
    {
        var states = imageUpload
            .ScreenshotImageUploads.Select(screenshot => screenshot.UploadState)
            .ToList();

        if (states.Contains(UploadState.Failed))
        {
            return UploadState.Failed;
        }

        if (states.Contains(UploadState.Uploading))
        {
            return UploadState.Uploading;
        }

        return states.Contains(UploadState.Pending) ? UploadState.Pending : null;
    }

    private static List<string> GetFailedScreenshotUploadErrorMessages(
        ReleaseOverviewImageUploadReadModel imageUpload
    )
    {
        return imageUpload
            .ScreenshotImageUploads.Where(screenshot =>
                screenshot.UploadState is UploadState.Failed
            )
            .SelectMany(screenshot => screenshot.ErrorMessages)
            .Distinct()
            .ToList();
    }

    private string GetScreenshotTitle(ReleaseOverviewScreenshotImageUploadReadModel screenshot)
    {
        if (screenshot.Kind is ReleaseScreenshotKind.ScreenshotGrid)
        {
            return L["ScreenshotGrid"];
        }

        var timestamp =
            screenshot.Timestamp?.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            ?? string.Empty;

        return $"{L["ScreenshotNumber", screenshot.Index]} · {timestamp}";
    }
}
