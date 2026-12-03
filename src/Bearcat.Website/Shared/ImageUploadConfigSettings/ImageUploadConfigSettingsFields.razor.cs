using BlazorBlueprint.Primitives;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared.ImageUploadConfigSettings;

public partial class ImageUploadConfigSettingsFields : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public ImageUploadConfigSettingsFormModel FormModel { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public IReadOnlyDictionary<int, string> ImageHosterRegistrationOptions { get; set; } = null!;

    [Parameter]
    public bool IsImageHosterSelectionDisabled { get; set; }

    [Parameter]
    public bool ShowUploadContentFields { get; set; } = true;

    [Parameter]
    public EventCallback SettingsChanged { get; set; }

    private IReadOnlyList<SelectOption<int?>> ImageHosterRegistrationSelectOptions =>
        ImageHosterRegistrationOptions
            .OrderBy(option => option.Value)
            .Select(option => new SelectOption<int?>(option.Key, option.Value))
            .ToList();

    private async Task NotifySettingsChangedAsync()
    {
        await SettingsChanged.InvokeAsync();
    }
}
