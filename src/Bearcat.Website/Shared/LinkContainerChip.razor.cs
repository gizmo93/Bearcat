using Bearcat.Domain.ValueObjects;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared;

public partial class LinkContainerChip : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public string LinkCrypterRegistrationName { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public LinkCrypterContainerState State { get; set; }

    [Parameter]
    [EditorRequired]
    public string ContainerUrl { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<string> Errors { get; set; } = [];

    [Parameter]
    public LinkCrypterContainerScope Scope { get; set; } = LinkCrypterContainerScope.Release;

    [Parameter]
    public string? CoverageText { get; set; }

    [Parameter]
    public string? CoverageTitle { get; set; }

    [Parameter]
    public EventCallback OnDeleteRequested { get; set; }

    [Parameter]
    public bool HasActiveLinkCrypterConfig { get; set; }

    [Parameter]
    public bool IsActionRunning { get; set; }

    [Parameter]
    public EventCallback OnForceUpdateRequested { get; set; }

    [Parameter]
    public EventCallback OnRecreateRequested { get; set; }

    private bool IsCreated => State is LinkCrypterContainerState.Created;

    private bool HasUrl => !string.IsNullOrWhiteSpace(ContainerUrl);

    private bool HasErrors => Errors.Any(error => !string.IsNullOrWhiteSpace(error));

    private bool IsDeleteButtonShown =>
        State is LinkCrypterContainerState.CreationFailed && OnDeleteRequested.HasDelegate;

    private bool IsForceUpdateButtonShown =>
        State is LinkCrypterContainerState.Created or LinkCrypterContainerState.UpdateFailed
        && HasActiveLinkCrypterConfig
        && OnForceUpdateRequested.HasDelegate;

    private bool IsRecreateButtonShown =>
        State is LinkCrypterContainerState.UpdateFailed
        && HasActiveLinkCrypterConfig
        && OnRecreateRequested.HasDelegate;

    private BadgeVariant StateBadgeVariant =>
        State switch
        {
            LinkCrypterContainerState.Created => BadgeVariant.Secondary,
            LinkCrypterContainerState.CreationFailed => BadgeVariant.Destructive,
            LinkCrypterContainerState.UpdateFailed => BadgeVariant.Destructive,
            _ => BadgeVariant.Outline,
        };
}
