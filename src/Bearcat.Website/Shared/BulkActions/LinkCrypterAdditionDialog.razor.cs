using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.Repositories;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.LinkCrypterSettings;
using Bearcat.Website.Shared.UploadTargets;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.BulkActions;

public partial class LinkCrypterAdditionDialog(IScopedOperationRunner operationRunner)
    : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public string ScopeDescription { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<LinkCrypterContainerScope> ContainerScopes { get; set; } = [];

    [Parameter]
    [EditorRequired]
    public string HosterFilterLabel { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public string HintText { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public string RequeueAffectedEntriesLabel { get; set; } = string.Empty;

    [Parameter]
    [EditorRequired]
    public Func<
        LinkCrypterAdditionSettings,
        Task<BulkActionPreview>
    > LoadPreviewAsync { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public Func<LinkCrypterAdditionSettings, Task<string>> ApplyChangeAsync { get; set; } = null!;

    [CascadingParameter]
    public IDialogReference DialogRef { get; set; } = null!;

    private readonly LinkCrypterSettingsFormModel formModel = new();
    private IReadOnlyList<LinkCrypterOptionReadModel> linkCrypterOptions = [];
    private IReadOnlyList<UploadTargetHoster> hosters = [];
    private string? hosterClassName;
    private bool requeueAffectedEntries = true;
    private BulkActionPreview? preview;
    private int latestPreviewRequestNumber;
    private bool isInitialized;
    private bool isLoadingPreview;
    private bool isExecuting;

    private bool CanExecute =>
        preview is not null && !isLoadingPreview && !isExecuting && preview.ChangeCount > 0;

    private IReadOnlyList<SelectOption<string>> HosterSelectOptions =>
        new[] { new SelectOption<string>(string.Empty, L["LinkCrypterAdditionAllHosters"]) }
            .Concat(
                hosters.Select(hoster => new SelectOption<string>(
                    hoster.HosterClassName,
                    hoster.HosterName
                ))
            )
            .ToList();

    protected override async Task OnInitializedAsync()
    {
        formModel.ContainerScope = ContainerScopes[0];

        linkCrypterOptions = await operationRunner.RunAsync(
            (IUploadConfigLinkCrypterReadRepository repository) =>
                repository.GetLinkCrypterOptionsAsync()
        );

        var uploadTargetChoices = await UploadTargetChoices.LoadAsync(operationRunner);

        hosters = uploadTargetChoices.GetHosters().Where(hoster => !hoster.IsVideoHoster).ToList();

        isInitialized = true;
    }

    private async Task SetHosterClassNameAsync(string selectedHosterClassName)
    {
        hosterClassName = string.IsNullOrEmpty(selectedHosterClassName)
            ? null
            : selectedHosterClassName;

        await ReloadPreviewAsync();
    }

    private async Task ReloadPreviewAsync()
    {
        var previewRequestNumber = ++latestPreviewRequestNumber;

        if (formModel.LinkCrypterRegistrationId is null)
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

    private LinkCrypterAdditionSettings CreateSettings()
    {
        var linkCrypterOption = formModel.FindSelectedLinkCrypterOption(linkCrypterOptions);

        return new LinkCrypterAdditionSettings(
            LinkCrypterRegistrationId: formModel.LinkCrypterRegistrationId!.Value,
            ContainerScope: formModel.ContainerScope,
            Password: formModel.Password,
            EnableCaptcha: formModel.IsCaptchaEnabledFor(linkCrypterOption),
            EnableContainerDownload: formModel.IsContainerDownloadEnabledFor(linkCrypterOption),
            EnableClickAndLoad: formModel.IsClickAndLoadEnabledFor(linkCrypterOption),
            HosterClassName: hosterClassName,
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
