using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.UseCases.ManageUploads.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Pages.ManageUploads;
using Bearcat.Website.Shared;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardHosterHealthChart(NavigationManager navigationManager)
{
    private const double BytesPerGigabyte = 1024.0 * 1024.0 * 1024.0;
    private const double BytesPerTerabyte = BytesPerGigabyte * 1024.0;
    private const long TerabyteThresholdBytes = 1024L * 1024L * 1024L * 1024L;

    private HosterStatusChartMode mode = HosterStatusChartMode.Uploads;
    private List<HosterHealthReadModel> hosterRows = [];
    private List<OnlineVolumeHosterRow> onlineVolumeRows = [];
    private bool onlineVolumeUseTerabytes;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<HosterHealthReadModel> HosterHealth { get; set; } = [];

    [Parameter]
    public IReadOnlyList<HosterOnlineVolumeReadModel> OnlineVolumeByHoster { get; set; } = [];

    [Parameter]
    public bool IsLoading { get; set; }

    private int CaptchaCount =>
        HosterHealth.Count(hoster => hoster.IsActive && hoster.RequiresCaptchaVerification);

    private int UnreadableSecretsCount => HosterHealth.Count(hoster => hoster.HasUnreadableSecrets);

    private int TotalFailedUploadCount => HosterHealth.Sum(hoster => hoster.FailedUploadCount);

    private static string FailedUploadsHref =>
        UploadSearchUrl.Build(
            new UploadSearchQuery(UploadState: UploadState.Failed),
            page: 1,
            pageSize: SearchUrlParameters.DefaultPageSize
        );

    private string Subtitle =>
        mode switch
        {
            HosterStatusChartMode.Uploads => L["DashboardHosterHealthDescription"],
            HosterStatusChartMode.OnlineVolume => L["DashboardHosterOnlineVolumeDescription"],
            _ => L["DashboardHosterHealthDescription"],
        };

    private string OnlineVolumeUnit => onlineVolumeUseTerabytes ? "TB" : "GB";

    private string OnlineVolumeSeriesName =>
        onlineVolumeUseTerabytes
            ? L["DashboardOnlineVolumeSeriesTb"]
            : L["DashboardOnlineVolumeSeriesGb"];

    private string UploadsChartHeight => $"{Math.Clamp(hosterRows.Count * 42 + 96, 260, 440)}px";

    private string OnlineVolumeChartHeight =>
        $"{Math.Clamp(onlineVolumeRows.Count * 42 + 96, 260, 440)}px";

    protected override void OnParametersSet()
    {
        hosterRows = HosterHealth
            .Where(hoster =>
                hoster.OnlineCount
                    + hoster.PartiallyOnlineCount
                    + hoster.OfflineCount
                    + hoster.UnknownCount
                    + hoster.FailedUploadCount
                > 0
            )
            .ToList();

        var maxOnlineBytes =
            OnlineVolumeByHoster.Count > 0
                ? OnlineVolumeByHoster.Max(entry => entry.OnlineBytes)
                : 0L;
        onlineVolumeUseTerabytes = maxOnlineBytes >= TerabyteThresholdBytes;
        var divisor = onlineVolumeUseTerabytes ? BytesPerTerabyte : BytesPerGigabyte;
        var decimals = onlineVolumeUseTerabytes ? 2 : 1;

        onlineVolumeRows = OnlineVolumeByHoster
            .Select(entry => new OnlineVolumeHosterRow(
                entry.HosterRegistrationId,
                entry.HosterName,
                Math.Round(entry.OnlineBytes / divisor, decimals)
            ))
            .ToList();
    }

    private void OnHosterBarClick(ChartClickEventArgs e)
    {
        if (e.DataIndex < 0 || e.DataIndex >= hosterRows.Count)
        {
            return;
        }

        OnlineState? onlineState = e.SeriesIndex switch
        {
            0 => OnlineState.Online,
            1 => OnlineState.PartiallyOnline,
            2 => OnlineState.Offline,
            3 => OnlineState.Unknown,
            _ => null,
        };

        if (onlineState is null)
        {
            return;
        }

        var hoster = hosterRows[e.DataIndex];
        navigationManager.NavigateTo(
            UploadSearchUrl.Build(
                new UploadSearchQuery(
                    OnlineState: onlineState,
                    HosterRegistrationId: hoster.HosterRegistrationId
                ),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private void OnOnlineVolumeBarClick(ChartClickEventArgs e)
    {
        if (e.DataIndex < 0 || e.DataIndex >= onlineVolumeRows.Count)
        {
            return;
        }

        var clicked = onlineVolumeRows[e.DataIndex];
        navigationManager.NavigateTo(
            UploadSearchUrl.Build(
                new UploadSearchQuery(
                    OnlineState: OnlineState.Online,
                    HosterRegistrationId: clicked.HosterRegistrationId
                ),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
        );
    }

    private sealed record OnlineVolumeHosterRow(
        int HosterRegistrationId,
        string HosterName,
        double Volume
    );
}
