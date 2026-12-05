using Bearcat.Domain.UseCases.ManageReleases;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Nfo;

public partial class SaveNfoFileMenuItem(ToastService toastService) : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public ReleaseNfoReadModel? ReleaseNfo { get; set; }

    [Parameter]
    [EditorRequired]
    public string? ReleaseFolderPath { get; set; }

    [Parameter]
    [EditorRequired]
    public string ReleaseName { get; set; } = string.Empty;

    [Parameter]
    public bool Disabled { get; set; }

    private bool hasLocalNfo;

    private bool CanSaveNfoFile =>
        !Disabled
        && ReleaseNfo is not null
        && !hasLocalNfo
        && !string.IsNullOrWhiteSpace(ReleaseFolderPath);

    protected override void OnParametersSet()
    {
        hasLocalNfo = ReleaseNfoService.HasLocalNfo(ReleaseFolderPath);
    }

    private async Task SaveNfoFileAsync()
    {
        try
        {
            var result = await ReleaseNfoService.SaveNfoFileAsync(
                ReleaseFolderPath,
                ReleaseNfo!.FileName,
                ReleaseName,
                ReleaseNfo.Content
            );

            switch (result)
            {
                case ReleaseNfoFileSaveResult.Saved:
                    hasLocalNfo = true;
                    toastService.Success(L["NfoFileSaved", ReleaseNfo.FileName]);
                    break;
                case ReleaseNfoFileSaveResult.AlreadyExists:
                    hasLocalNfo = true;
                    toastService.Error(L["NfoFileAlreadyExists"]);
                    break;
                case ReleaseNfoFileSaveResult.ReleaseFolderMissing:
                    toastService.Error(L["ReleaseFolderMissing"]);
                    break;
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            toastService.Error(L["NfoFileSaveFailed", exception.Message]);
        }
    }
}
