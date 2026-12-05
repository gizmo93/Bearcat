using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Nfo;

public partial class ReleaseNfoSection : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public ReleaseNfoReadModel? ReleaseNfo { get; set; }
}
