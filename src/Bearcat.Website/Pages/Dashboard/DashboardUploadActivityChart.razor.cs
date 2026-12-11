using System.Globalization;
using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.UseCases.ManageUploads.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Pages.ManageUploads;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardUploadActivityChart(NavigationManager navigationManager)
{
    private const int ChartColorCount = 20;
    private const string DateKey = "Date";
    private const double BytesPerGigabyte = 1024.0 * 1024.0 * 1024.0;

    private readonly List<ChartSeries> hosterChartSeries = [];
    private IReadOnlyList<object> hosterChartRows = [];
    private ChartConfig hosterChartConfig = ChartConfig.Create();
    private IReadOnlyList<VolumeChartRow> volumeChartRows = [];
    private IReadOnlyList<OutcomeChartRow> outcomeChartRows = [];
    private IReadOnlyList<NewReleaseChartRow> newReleaseChartRows = [];
    private UploadActivityChartMode mode = UploadActivityChartMode.ByHoster;

    [Parameter]
    [EditorRequired]
    public DashboardDataSnapshot Data { get; set; } = DashboardDataSnapshot.Empty;

    [Parameter]
    public bool IsLoading { get; set; }

    private string Subtitle =>
        mode switch
        {
            UploadActivityChartMode.ByHoster => L["UploadsPerDayByHoster"],
            UploadActivityChartMode.Volume => L["DashboardUploadVolumeDescription"],
            UploadActivityChartMode.Outcomes => L["DashboardUploadOutcomesDescription"],
            UploadActivityChartMode.NewReleases => L["DashboardNewReleasesDescription"],
            _ => L["UploadsPerDayByHoster"],
        };

    protected override void OnParametersSet()
    {
        BuildHosterSeries(Data.UploadsPerDay);
        volumeChartRows = Data
            .UploadVolumePerDay.Select(entry => new VolumeChartRow(
                entry.Day.ToString("d", CultureInfo.CurrentCulture),
                Math.Round(entry.TotalBytes / BytesPerGigabyte, 2)
            ))
            .ToList();
        outcomeChartRows = Data
            .UploadOutcomesPerDay.Select(entry => new OutcomeChartRow(
                entry.Day.ToString("d", CultureInfo.CurrentCulture),
                entry.CompletedCount,
                entry.FailedCount,
                entry.CanceledCount
            ))
            .ToList();
        newReleaseChartRows = Data
            .ReleasesCreatedPerDay.Select(entry => new NewReleaseChartRow(
                entry.Day.ToString("d", CultureInfo.CurrentCulture),
                entry.ReleaseCount
            ))
            .ToList();
    }

    private void BuildHosterSeries(IReadOnlyList<UploadDayReadModel> uploads)
    {
        hosterChartSeries.Clear();

        var hosterNames = uploads
            .Select(upload => upload.HosterName)
            .Distinct(StringComparer.CurrentCulture)
            .Order(StringComparer.CurrentCulture)
            .ToList();

        for (var index = 0; index < hosterNames.Count; index++)
        {
            hosterChartSeries.Add(new ChartSeries($"Hoster{index}", hosterNames[index]));
        }

        var seriesKeyByHoster = hosterChartSeries.ToDictionary(
            series => series.Name,
            series => series.DataKey,
            StringComparer.CurrentCulture
        );

        var columns = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            [DateKey] = typeof(string),
        };

        foreach (var series in hosterChartSeries)
        {
            columns[series.DataKey] = typeof(int);
        }

        var dynamicData = new DynamicChartData(columns);

        foreach (var dayGroup in uploads.GroupBy(upload => upload.Day).OrderBy(group => group.Key))
        {
            var row = dynamicData.AddRow();
            row.Set(DateKey, dayGroup.Key.ToString("d", CultureInfo.CurrentCulture));

            foreach (var upload in dayGroup)
            {
                row.Add(seriesKeyByHoster[upload.HosterName], upload.UploadCount);
            }
        }

        hosterChartRows = dynamicData.Rows;

        hosterChartConfig = ChartConfig.Create(
            hosterChartSeries
                .Select(
                    (series, index) =>
                        (
                            series.DataKey,
                            new ChartSeriesConfig
                            {
                                Label = series.Name,
                                Color = $"var(--chart-{index % ChartColorCount + 1})",
                            }
                        )
                )
                .ToArray()
        );
    }

    private void OnHosterBarClick(ChartClickEventArgs e)
    {
        var hoster = Data.HosterHealth.FirstOrDefault(h =>
            string.Equals(h.HosterName, e.SeriesName, StringComparison.OrdinalIgnoreCase)
        );

        if (hoster is null)
        {
            return;
        }

        navigationManager.NavigateTo(
            UploadSearchUrl.Build(
                new UploadSearchQuery(HosterRegistrationId: hoster.HosterRegistrationId),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private void OnOutcomeBarClick(ChartClickEventArgs e)
    {
        UploadState? state = e.SeriesIndex switch
        {
            0 => UploadState.Completed,
            1 => UploadState.Failed,
            2 => UploadState.Canceled,
            _ => null,
        };

        if (state is null)
        {
            return;
        }

        navigationManager.NavigateTo(
            UploadSearchUrl.Build(
                new UploadSearchQuery(UploadState: state),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private void OnNewReleasePointClick(ChartClickEventArgs _)
    {
        navigationManager.NavigateTo("/releases");
    }

    private sealed record ChartSeries(string DataKey, string Name);

    private sealed record VolumeChartRow(string Date, double VolumeGb);

    private sealed record OutcomeChartRow(
        string Date,
        int CompletedCount,
        int FailedCount,
        int CanceledCount
    );

    private sealed record NewReleaseChartRow(string Date, int ReleaseCount);
}
