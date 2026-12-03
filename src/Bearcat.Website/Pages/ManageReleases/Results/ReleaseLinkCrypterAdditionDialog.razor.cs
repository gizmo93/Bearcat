using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;
using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.Repositories;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.ScopedOperations;
using Bearcat.Website.Shared.LinkCrypterSettings;
using Bearcat.Website.Shared.UploadTargets;
using BlazorBlueprint.Components;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleaseLinkCrypterAdditionDialog(IScopedOperationRunner operationRunner)
    : ComponentBase
{
    private static readonly IReadOnlyList<LinkCrypterContainerScope> ContainerScopes =
    [
        LinkCrypterContainerScope.Release,
        LinkCrypterContainerScope.ReleaseAllHosters,
    ];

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

    private readonly LinkCrypterSettingsFormModel formModel = new();
    private IReadOnlyList<LinkCrypterOptionReadModel> linkCrypterOptions = [];
    private IReadOnlyList<UploadTargetHoster> hosters = [];
    private string? hosterClassName;
    private bool requeueAffectedReleases = true;
    private ReleaseLinkCrypterAdditionPreview? preview;
    private int latestPreviewRequestNumber;
    private bool isInitialized;
    private bool isLoadingPreview;
    private bool isExecuting;

    private bool IsReleaseAllHostersScope =>
        formModel.ContainerScope == LinkCrypterContainerScope.ReleaseAllHosters;

    private bool CanExecute =>
        preview is not null
        && !isLoadingPreview
        && !isExecuting
        && preview.UploadConfigCountToExtend > 0;

    private IReadOnlyList<SelectOption<string>> HosterSelectOptions =>
        new[] { new SelectOption<string>(string.Empty, L["ReleaseLinkCrypterAdditionAllHosters"]) }
            .Concat(
                hosters.Select(hoster => new SelectOption<string>(
                    hoster.HosterClassName,
                    hoster.HosterName
                ))
            )
            .ToList();

    protected override async Task OnInitializedAsync()
    {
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

        var request = CreateRequest();

        var loadedPreview = AllHitsOfSearchQuery is { } query
            ? await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(query, request, CancellationToken.None)
            )
            : await operationRunner.RunAsync(
                (ReleaseLinkCrypterAdditionService service) =>
                    service.GetPreviewAsync(SelectedReleaseIds, request, CancellationToken.None)
            );

        if (previewRequestNumber != latestPreviewRequestNumber)
        {
            return;
        }

        preview = loadedPreview;
        isLoadingPreview = false;
    }

    private ReleaseLinkCrypterAdditionRequest CreateRequest()
    {
        var linkCrypterOption = formModel.FindSelectedLinkCrypterOption(linkCrypterOptions);

        return new ReleaseLinkCrypterAdditionRequest(
            LinkCrypterRegistrationId: formModel.LinkCrypterRegistrationId!.Value,
            ContainerScope: formModel.ContainerScope,
            Password: formModel.Password,
            EnableCaptcha: formModel.IsCaptchaEnabledFor(linkCrypterOption),
            EnableContainerDownload: formModel.IsContainerDownloadEnabledFor(linkCrypterOption),
            EnableClickAndLoad: formModel.IsClickAndLoadEnabledFor(linkCrypterOption),
            HosterClassName: hosterClassName,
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
                    (ReleaseLinkCrypterAdditionService service) =>
                        service.ExecuteAsync(query, request, CancellationToken.None)
                )
                : await operationRunner.RunAsync(
                    (ReleaseLinkCrypterAdditionService service) =>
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
