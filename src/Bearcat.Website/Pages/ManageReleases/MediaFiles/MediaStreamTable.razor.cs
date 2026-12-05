using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.MediaFiles;

public partial class MediaStreamTable : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<MediaStreamRow> Rows { get; set; } = [];
}
