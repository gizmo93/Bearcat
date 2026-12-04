using Bearcat.Domain.UseCases.ManageForumPostTemplates.ReadModels;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Nfo;

public partial class GenerateNfoMenuItems : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<ForumPostTemplateSummaryReadModel> Templates { get; set; } = [];

    [Parameter]
    [EditorRequired]
    public string Label { get; set; } = string.Empty;

    [Parameter]
    public string IconName { get; set; } = "sparkles";

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public string? DisabledReason { get; set; }

    [Parameter]
    public EventCallback<int?> OnGenerate { get; set; }

    private bool IsDisabled => Disabled || DisabledReason is not null;

    private Task GenerateWithOnlyAvailableChoiceAsync() =>
        OnGenerate.InvokeAsync(Templates.SingleOrDefault()?.ForumPostTemplateId);
}
