using Bearcat.Domain.UseCases.ManageImageUploadConfigs.Repositories;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.ImageUploadConfigSettings;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.BulkActions;

public partial class ImageHosterAdditionDialog(IScopedOperationRunner operationRunner)
    : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public string ScopeDescription { get; set; } = string.Empty;

    [Parameter]
    public bool ShowUploadContentFields { get; set; } = true;

    [Parameter]
    [EditorRequired]
    public string HintText { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public string RequeueAffectedEntriesLabel { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public Func<
        ImageHosterAdditionSettings,
        Task<BulkActionPreview>
    > LoadPreviewAsync { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public Func<ImageHosterAdditionSettings, Task<string>> ApplyChangeAsync { get; set; } = null!;

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private readonly ImageUploadConfigSettingsFormModel formModel = new();
    private IReadOnlyDictionary<int, string> imageHosterRegistrationOptions = null!;
    private bool requeueAffectedEntries = true;
    private BulkActionPreview? preview;
    private int latestPreviewRequestNumber;
    private bool isInitialized;
    private bool isLoadingPreview;
    private bool isExecuting;

    private bool CanExecute =>
        preview is not null
        && !isLoadingPreview
        && !isExecuting
        && formModel.HasUploadContent
        && preview.ChangeCount > 0;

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

        var loadedPreview = await LoadPreviewAsync(CreateSettings());

        if (previewRequestNumber != latestPreviewRequestNumber)
        {
            return;
        }

        preview = loadedPreview;
        isLoadingPreview = false;
    }

    private ImageHosterAdditionSettings CreateSettings()
    {
        return new ImageHosterAdditionSettings(
            ImageHosterRegistrationId: formModel.ImageHosterRegistrationId!.Value,
            Name: formModel.Name,
            UploadCover: formModel.UploadCover,
            UploadScreenshots: formModel.UploadScreenshots,
            UploadScreenshotGrid: formModel.UploadScreenshotGrid,
            RequeueAffectedEntries: requeueAffectedEntries
        );
    }

    private async Task ExecuteAsync()
    {
        isExecuting = true;

        try
        {
            var successMessage = await ApplyChangeAsync(CreateSettings());
            await DialogRef.CloseAsync(DialogResult.Ok(successMessage));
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
