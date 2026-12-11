using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Localization;
using Bearcat.Website.Pages.ManageReleases;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardLibraryDistributionChart(NavigationManager navigationManager)
{
    private const int MaxReleaseGroupSlices = 5;

    private readonly List<OnlineStateSlice> onlineStateRows = [];
    private readonly List<ContentTypeSlice> contentTypeRows = [];
    private readonly List<ReleaseGroupSlice> releaseGroupRows = [];
    private LibraryDistributionChartMode mode = LibraryDistributionChartMode.OnlineState;

    [Parameter]
    [EditorRequired]
    public DashboardDataSnapshot Data { get; set; } = DashboardDataSnapshot.Empty;

    [Parameter]
    public bool IsLoading { get; set; }

    private int TotalReleaseCount => Data.ReleaseOnlineStateSummary.TotalReleaseCount;

    protected override void OnParametersSet()
    {
        onlineStateRows.Clear();
        foreach (var count in Data.ReleaseOnlineStateSummary.Counts.Where(c => c.ReleaseCount > 0))
        {
            onlineStateRows.Add(
                new OnlineStateSlice(
                    L.Localize(count.OnlineState),
                    count.ReleaseCount,
                    count.OnlineState
                )
            );
        }

        contentTypeRows.Clear();
        foreach (var entry in Data.ReleaseDistribution.ByContentType.Where(c => c.ReleaseCount > 0))
        {
            contentTypeRows.Add(
                new ContentTypeSlice(
                    L.Localize(entry.ContentType),
                    entry.ReleaseCount,
                    entry.ContentType
                )
            );
        }

        releaseGroupRows.Clear();
        var nonEmptyGroups = Data
            .ReleaseDistribution.ByReleaseGroup.Where(group => group.ReleaseCount > 0)
            .ToList();

        foreach (var group in nonEmptyGroups.Take(MaxReleaseGroupSlices))
        {
            var groupName = string.IsNullOrWhiteSpace(group.ReleaseGroupName)
                ? L["Unknown"]
                : group.ReleaseGroupName.Trim();

            releaseGroupRows.Add(
                new ReleaseGroupSlice(groupName, group.ReleaseCount, group.ReleaseGroupId)
            );
        }

        if (nonEmptyGroups.Count > MaxReleaseGroupSlices)
        {
            var otherCount = nonEmptyGroups.Skip(MaxReleaseGroupSlices).Sum(g => g.ReleaseCount);
            releaseGroupRows.Add(
                new ReleaseGroupSlice(L["DashboardOtherGroups"], otherCount, null)
            );
        }
    }

    private void OnOnlineStateSliceClick(ChartClickEventArgs e)
    {
        if (e.DataIndex < 0 || e.DataIndex >= onlineStateRows.Count)
        {
            return;
        }

        var slice = onlineStateRows[e.DataIndex];
        navigationManager.NavigateTo(
            ReleaseSearchUrl.Build(
                new ReleaseSearchQuery(OnlineState: slice.OnlineState),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private void OnContentTypeSliceClick(ChartClickEventArgs e)
    {
        if (e.DataIndex < 0 || e.DataIndex >= contentTypeRows.Count)
        {
            return;
        }

        var slice = contentTypeRows[e.DataIndex];
        navigationManager.NavigateTo(
            ReleaseSearchUrl.Build(
                new ReleaseSearchQuery(ReleaseContentType: slice.ContentType),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private void OnReleaseGroupSliceClick(ChartClickEventArgs e)
    {
        if (e.DataIndex < 0 || e.DataIndex >= releaseGroupRows.Count)
        {
            return;
        }

        var slice = releaseGroupRows[e.DataIndex];
        var url = slice.ReleaseGroupId is { } groupId
            ? ReleaseSearchUrl.Build(
                new ReleaseSearchQuery(ReleaseGroupId: groupId),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
            : "/releases";

        navigationManager.NavigateTo(url);
    }

    private sealed record OnlineStateSlice(string Name, int Value, OnlineState OnlineState);

    private sealed record ContentTypeSlice(string Name, int Value, ReleaseContentType ContentType);

    private sealed record ReleaseGroupSlice(string Name, int Value, int? ReleaseGroupId);
}
