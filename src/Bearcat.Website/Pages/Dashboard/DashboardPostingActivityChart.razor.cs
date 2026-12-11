using System.Globalization;
using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.ValueObjects;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardPostingActivityChart(NavigationManager navigationManager)
{
    private IReadOnlyList<PostingDayChartRow> chartRows = [];

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<PostingActivityDayReadModel> PostingActivity { get; set; } = [];

    [Parameter]
    public bool IsLoading { get; set; }

    protected override void OnParametersSet()
    {
        chartRows = PostingActivity
            .Select(entry => new PostingDayChartRow(
                entry.Day.ToString("d", CultureInfo.CurrentCulture),
                entry.PostedCount,
                entry.UpdatedCount,
                entry.ThreadSelectionNeededCount,
                entry.FailedCount
            ))
            .ToList();
    }

    private void OnPostingBarClick(ChartClickEventArgs e)
    {
        ForumPostingActivityKind? kind = e.SeriesIndex switch
        {
            0 => ForumPostingActivityKind.Posted,
            1 => ForumPostingActivityKind.Updated,
            2 => ForumPostingActivityKind.ThreadSelectionNeeded,
            3 => ForumPostingActivityKind.PostFailed,
            _ => null,
        };

        var url = kind is null ? "/posting-activity" : $"/posting-activity?kind={kind}";
        navigationManager.NavigateTo(url);
    }

    private sealed record PostingDayChartRow(
        string Date,
        int PostedCount,
        int UpdatedCount,
        int ThreadSelectionNeededCount,
        int FailedCount
    );
}
