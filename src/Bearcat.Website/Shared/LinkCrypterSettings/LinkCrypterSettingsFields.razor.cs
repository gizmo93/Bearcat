using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Localization;
using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.LinkCrypterSettings;

public partial class LinkCrypterSettingsFields : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public LinkCrypterSettingsFormModel FormModel { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<LinkCrypterOptionReadModel> LinkCrypterOptions { get; set; } = [];

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<LinkCrypterContainerScope> ContainerScopes { get; set; } = [];

    [Parameter]
    public bool IsLinkCrypterSelectionDisabled { get; set; }

    [Parameter]
    public bool ShowContainerScopeField { get; set; } = true;

    [Parameter]
    public EventCallback SettingsChanged { get; set; }

    private LinkCrypterOptionReadModel? SelectedLinkCrypterOption =>
        FormModel.FindSelectedLinkCrypterOption(LinkCrypterOptions);

    private IReadOnlyList<SelectOption<int?>> LinkCrypterSelectOptions =>
        LinkCrypterOptions
            .OrderBy(option => option.Name)
            .Select(option => new SelectOption<int?>(option.LinkCrypterRegistrationId, option.Name))
            .ToList();

    private IReadOnlyList<SelectOption<LinkCrypterContainerScope>> ContainerScopeSelectOptions =>
        ContainerScopes
            .Select(scope => new SelectOption<LinkCrypterContainerScope>(scope, L.Localize(scope)))
            .ToList();

    private async Task ApplyLinkCrypterRegistrationChangeAsync()
    {
        FormModel.ResetEnableFlagsToSupportOf(SelectedLinkCrypterOption);
        await SettingsChanged.InvokeAsync();
    }

    private async Task NotifySettingsChangedAsync()
    {
        await SettingsChanged.InvokeAsync();
    }
}
