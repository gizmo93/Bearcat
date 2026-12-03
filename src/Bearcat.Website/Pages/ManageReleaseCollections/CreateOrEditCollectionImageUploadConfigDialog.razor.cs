using Bearcat.Domain.UseCases.ManageImageUploadConfigs;
using Bearcat.Domain.UseCases.ManageImageUploadConfigs.Repositories;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.ImageUploadConfigSettings;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Bearcat.Website.Pages.ManageReleaseCollections;

public partial class CreateOrEditCollectionImageUploadConfigDialog(
    IScopedOperationRunner operationRunner
) : ComponentBase
{
    [Parameter]
    public int ReleaseCollectionId { get; set; }

    [Parameter]
    public int? ImageUploadConfigId { get; set; }

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private bool IsEdit => ImageUploadConfigId.HasValue;
    private ImageUploadConfigSettingsFormModel formModel = null!;
    private EditContext editContext = null!;
    private ValidationMessageStore messageStore = null!;
    private IReadOnlyDictionary<int, string> imageHosterRegistrationOptions = null!;
    private bool isInitialized;

    protected override async Task OnInitializedAsync()
    {
        await InitializeFormModelAsync();
        imageHosterRegistrationOptions = await operationRunner.RunAsync(
            (IImageUploadConfigReadRepository repository) =>
                repository.GetImageHosterRegistrationOptionsAsync()
        );

        editContext = new EditContext(formModel);
        messageStore = new ValidationMessageStore(editContext);
        editContext.OnValidationRequested += HandleValidationRequested;
        isInitialized = true;
    }

    private async Task SaveAsync()
    {
        await operationRunner.RunAsync<ImageUploadConfigService>(async service =>
        {
            if (IsEdit)
            {
                await service.UpdateForCollectionAsync(
                    ImageUploadConfigId!.Value,
                    formModel.Name,
                    formModel.ImageHosterRegistrationId!.Value
                );
                return;
            }

            await service.CreateForCollectionAsync(
                ReleaseCollectionId,
                formModel.Name,
                formModel.ImageHosterRegistrationId!.Value
            );
        });

        await DialogRef.CloseAsync(DialogResult.Ok());
    }

    private void HandleValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        messageStore.Clear();

        if (formModel.ImageHosterRegistrationId is null)
        {
            messageStore.Add(
                () => formModel.ImageHosterRegistrationId!,
                L["ImageHosterRegistrationRequired"]
            );
        }
    }

    private async Task InitializeFormModelAsync()
    {
        if (!IsEdit)
        {
            formModel = new ImageUploadConfigSettingsFormModel();
            return;
        }

        var config = await operationRunner.RunAsync(
            (IImageUploadConfigReadRepository repository) =>
                repository.GetReadModelByIdAsync(ImageUploadConfigId!.Value)
        );

        formModel = new ImageUploadConfigSettingsFormModel
        {
            Name = config.Name,
            ImageHosterRegistrationId = config.ImageHosterRegistrationId,
        };
    }

    private async Task CancelAsync()
    {
        await DialogRef.CancelAsync();
    }
}
