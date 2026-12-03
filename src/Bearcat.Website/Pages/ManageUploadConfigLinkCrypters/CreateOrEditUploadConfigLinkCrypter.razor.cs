using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.Repositories;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.LinkCrypterSettings;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Bearcat.Website.Pages.ManageUploadConfigLinkCrypters;

public partial class CreateOrEditUploadConfigLinkCrypter(IScopedOperationRunner operationRunner)
    : ComponentBase
{
    [Parameter]
    public int UploadConfigId { get; set; }

    [Parameter]
    public int? UploadConfigLinkCrypterId { get; set; }

    [Parameter]
    public string? ReleaseName { get; set; }

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private static readonly IReadOnlyList<LinkCrypterContainerScope> ContainerScopes =
    [
        LinkCrypterContainerScope.Release,
        LinkCrypterContainerScope.ReleaseAllHosters,
    ];

    private IReadOnlyList<LinkCrypterOptionReadModel> linkCrypterOptions = [];
    private bool isInitialized;
    private LinkCrypterSettingsFormModel formModel = new();
    private EditContext editContext = null!;
    private ValidationMessageStore messageStore = null!;
    private UploadConfigLinkCrypterReadModel? configReadModel;

    private bool IsEdit => UploadConfigLinkCrypterId.HasValue;

    protected override async Task OnInitializedAsync()
    {
        linkCrypterOptions = await operationRunner.RunAsync(
            (IUploadConfigLinkCrypterReadRepository repository) =>
                repository.GetLinkCrypterOptionsAsync()
        );
        await InitializeFormModelAsync();

        editContext = new EditContext(formModel);
        editContext.OnValidationRequested += OnValidationRequested;
        messageStore = new ValidationMessageStore(editContext);

        isInitialized = true;
    }

    private async Task SaveAsync()
    {
        var linkCrypterOption = formModel.FindSelectedLinkCrypterOption(linkCrypterOptions);

        try
        {
            await operationRunner.RunAsync<UploadConfigLinkCrypterService>(async service =>
            {
                if (IsEdit)
                {
                    await service.UpdateAsync(
                        id: UploadConfigLinkCrypterId!.Value,
                        password: formModel.Password,
                        enableCaptcha: formModel.IsCaptchaEnabledFor(linkCrypterOption),
                        enableContainerDownload: formModel.IsContainerDownloadEnabledFor(
                            linkCrypterOption
                        ),
                        enableClickAndLoad: formModel.IsClickAndLoadEnabledFor(linkCrypterOption),
                        containerScope: formModel.ContainerScope
                    );
                    return;
                }

                await service.CreateAsync(
                    uploadConfigId: UploadConfigId,
                    linkCrypterRegistrationId: formModel.LinkCrypterRegistrationId!.Value,
                    password: formModel.Password,
                    enableCaptcha: formModel.IsCaptchaEnabledFor(linkCrypterOption),
                    enableContainerDownload: formModel.IsContainerDownloadEnabledFor(
                        linkCrypterOption
                    ),
                    enableClickAndLoad: formModel.IsClickAndLoadEnabledFor(linkCrypterOption),
                    containerScope: formModel.ContainerScope
                );
            });
        }
        catch (LinkCrypterRegistrationAlreadyUsedException)
        {
            messageStore.Add(
                () => formModel.LinkCrypterRegistrationId!,
                L["LinkCrypterRegistrationAlreadyUsed"]
            );
            editContext.NotifyValidationStateChanged();
            return;
        }

        await DialogRef.CloseAsync(DialogResult.Ok());
    }

    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        messageStore.Clear();

        if (formModel.LinkCrypterRegistrationId is null)
        {
            messageStore.Add(
                () => formModel.LinkCrypterRegistrationId!,
                L["SelectLinkCrypterRequired"]
            );
        }
    }

    private async Task InitializeFormModelAsync()
    {
        if (!IsEdit)
        {
            formModel = new LinkCrypterSettingsFormModel();
            return;
        }

        configReadModel = await operationRunner.RunAsync(
            (IUploadConfigLinkCrypterReadRepository repository) =>
                repository.GetByIdAsync(UploadConfigLinkCrypterId!.Value)
        );

        if (
            linkCrypterOptions.All(option =>
                option.LinkCrypterRegistrationId != configReadModel.LinkCrypterRegistrationId
            )
        )
        {
            linkCrypterOptions = linkCrypterOptions
                .Append(
                    new LinkCrypterOptionReadModel(
                        configReadModel.LinkCrypterRegistrationId,
                        configReadModel.LinkCrypterRegistrationName,
                        configReadModel.SupportsCaptcha,
                        configReadModel.SupportsContainerDownload,
                        configReadModel.SupportsClickAndLoad
                    )
                )
                .ToList();
        }

        formModel = new LinkCrypterSettingsFormModel
        {
            LinkCrypterRegistrationId = configReadModel.LinkCrypterRegistrationId,
            Password = configReadModel.Password,
            EnableCaptcha = configReadModel.EnableCaptcha,
            EnableContainerDownload = configReadModel.EnableContainerDownload,
            EnableClickAndLoad = configReadModel.EnableClickAndLoad,
            ContainerScope = configReadModel.ContainerScope,
        };
    }

    private async Task CancelAsync()
    {
        await DialogRef.CancelAsync();
    }
}
