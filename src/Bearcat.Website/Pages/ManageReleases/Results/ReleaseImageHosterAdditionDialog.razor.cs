using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;
using Bearcat.Domain.UseCases.ManageImageUploadConfigs.Repositories;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.ImageUploadConfigSettings;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleaseImageHosterAdditionDialog(IScopedOperationRunner operationRunner)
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

    private readonly ImageUploadConfigSettingsFormModel formModel = new();
    private IReadOnlyDictionary<int, string> imageHosterRegistrationOptions = null!;
    private bool requeueAffectedReleases = true;
    private ReleaseImageHosterAdditionPreview? preview;
    private int latestPreviewRequestNumber;
    private bool isInitialized;
    private bool isLoadingPreview;
    private bool isExecuting;

    private bool CanExecute =>
        preview is not null
        && !isLoadingPreview
        && !isExecuting
        && formModel.HasUploadContent
        && preview.ReleaseCountToExtend > 0;

    protected override async Task OnInitializedAsync()
    {
        imageHosterRegistrationOptions = await operationRunner.RunAsync(
            (IImageUploadConfigReadRepository repository) =>
                repository.GetImageHosterRegistrationOptionsAsync()
        );

        isInitialized = true;
    }

    private async Task ReloadPreviewAsync()
    {
        var previewRequestNumber = ++latestPreviewRequestNumber;

        if (formModel.ImageHosterRegistrationId is null)
        {
            preview = null;
            isLoadingPreview = false;
            return;
        }

        isLoadingPreview = true;

        var request = CreateRequest();

        var loadedPreview = AllHitsOfSearchQuery is { } query
            ? await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.GetPreviewAsync(query, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseImageHosterAdditionService service) =>
                    service.GetPreviewAsync(SelectedReleaseIds, request, CancellationToken.None)
            );

        if (previewRequestNumber != latestPreviewRequestNumber)
        {
            return;
        }

        preview = loadedPreview;
        isLoadingPreview = false;
    }

    private ReleaseImageHosterAdditionRequest CreateRequest()
    {
        return new ReleaseImageHosterAdditionRequest(
            ImageHosterRegistrationId: formModel.ImageHosterRegistrationId!.Value,
            Name: formModel.Name,
            UploadCover: formModel.UploadCover,
            UploadScreenshots: formModel.UploadScreenshots,
            UploadScreenshotGrid: formModel.UploadScreenshotGrid,
            RequeueAffectedReleases: requeueAffectedReleases
        );
    }

    private async Task ExecuteAsync()
    {
        isExecuting = true;

        try
        {
            var request = CreateRequest();

            var result = AllHitsOfSearchQuery is { } query
                ? await operationRunner.RunAsync(
                    (ReleaseImageHosterAdditionService service) =>
                        service.ExecuteAsync(query, request, CancellationToken.None)
                )
                : await operationRunner.RunAsync(
                    (ReleaseImageHosterAdditionService service) =>
                        service.ExecuteAsync(SelectedReleaseIds, request, CancellationToken.None)
                );

            await DialogRef.CloseAsync(DialogResult.Ok(result));
        }
        finally
        {
            isExecuting = false;
        }
    }

    private async Task CancelAsync()
    {
        await DialogRef.CancelAsync();
    }
}
