using Bearcat.Domain.UseCases.ManageLinkCrypters.Repositories;
using Bearcat.Domain.UseCases.ManageReleaseTemplates.UploadConfigLinkCrypterTemplates;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.LinkCrypterSettings;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Bearcat.Website.Pages.ManageReleaseTemplates;

public partial class CreateOrEditUploadConfigLinkCrypterTemplateDialog(
    IScopedOperationRunner operationRunner
) : ComponentBase
{
    [Parameter]
    public LinkCrypterSettingsFormModel FormModel { get; set; } = null!;

    [Parameter]
    public int UploadConfigTemplateId { get; set; }

    [Parameter]
    public int? UploadConfigLinkCrypterTemplateId { get; set; }

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private static readonly IReadOnlyList<LinkCrypterContainerScope> ContainerScopes =
        Enum.GetValues<LinkCrypterContainerScope>();

    private IReadOnlyList<LinkCrypterOptionReadModel> linkCrypterOptions = [];
    private EditContext editContext = null!;
    private ValidationMessageStore messageStore = null!;
    private bool isInitialized;
    private bool isEdit;

    protected override async Task OnInitializedAsync()
    {
        editContext = new EditContext(FormModel);
        messageStore = new ValidationMessageStore(editContext);
        editContext.OnValidationRequested += HandleValidationRequested;
        isEdit = UploadConfigLinkCrypterTemplateId is not null;

        var linkCrypterRegistrations = await operationRunner.RunAsync(
            (ILinkCrypterRegistrationReadRepository repository) => repository.GetAllAsync()
        );

        linkCrypterOptions = linkCrypterRegistrations
            .Select(linkCrypter => new LinkCrypterOptionReadModel(
                LinkCrypterRegistrationId: linkCrypter.LinkCrypterRegistrationId,
                Name: linkCrypter.Name,
                SupportsCaptcha: linkCrypter.SupportsCaptcha,
                SupportsContainerDownload: linkCrypter.SupportsContainerDownload,
                SupportsClickAndLoad: linkCrypter.SupportsClickAndLoad
            ))
            .ToList();

        isInitialized = true;
    }

    private async Task SaveAsync()
    {
        var linkCrypterOption = FormModel.FindSelectedLinkCrypterOption(linkCrypterOptions);

        try
        {
            await operationRunner.RunAsync<UploadConfigLinkCrypterTemplateService>(async service =>
            {
                if (isEdit)
                {
                    await service.UpdateAsync(
                        UploadConfigLinkCrypterTemplateId!.Value,
                        FormModel.Password,
                        FormModel.IsCaptchaEnabledFor(linkCrypterOption),
                        FormModel.IsContainerDownloadEnabledFor(linkCrypterOption),
                        FormModel.IsClickAndLoadEnabledFor(linkCrypterOption),
                        FormModel.ContainerScope
                    );
                    return;
                }

                await service.CreateAsync(
                    UploadConfigTemplateId,
                    FormModel.LinkCrypterRegistrationId!.Value,
                    FormModel.Password,
                    FormModel.IsCaptchaEnabledFor(linkCrypterOption),
                    FormModel.IsContainerDownloadEnabledFor(linkCrypterOption),
                    FormModel.IsClickAndLoadEnabledFor(linkCrypterOption),
                    FormModel.ContainerScope
                );
            });
        }
        catch (LinkCrypterRegistrationAlreadyUsedException)
        {
            messageStore.Add(
                () => FormModel.LinkCrypterRegistrationId!,
                L["LinkCrypterRegistrationAlreadyUsed"]
            );
            editContext.NotifyValidationStateChanged();
            return;
        }

        await DialogRef.CloseAsync(DialogResult.Ok());
    }

    private void HandleValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        messageStore.Clear();

        if (!isEdit && FormModel.LinkCrypterRegistrationId is null)
        {
            messageStore.Add(
                () => FormModel.LinkCrypterRegistrationId!,
                L["SelectLinkCrypterRequired"]
            );
        }
    }

    private async Task CancelAsync()
    {
        await DialogRef.CancelAsync();
    }
}
