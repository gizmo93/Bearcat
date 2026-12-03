using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.ManageReleases.Results;

public partial class ReleaseBulkActionScopeText : ComponentBase
{
    [Parameter]
    public int SelectedReleaseCount { get; set; }

    [Parameter]
    public bool AreAllSearchHitsSelected { get; set; }

    [Parameter]
    public int AllHitsCount { get; set; }

    [Parameter]
    public bool HasActiveFilters { get; set; }

    private string ScopeText
    {
        get
        {
            if (!AreAllSearchHitsSelected)
            {
                return L["ReleaseBulkActionScopeSelectedReleases", SelectedReleaseCount];
            }

            return HasActiveFilters
                ? L["ReleaseBulkActionScopeAllSearchHits", AllHitsCount]
                : L["ReleaseBulkActionScopeAllReleases", AllHitsCount];
        }
    }
}
