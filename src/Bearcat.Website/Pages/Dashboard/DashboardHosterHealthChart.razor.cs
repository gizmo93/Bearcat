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
    private List<HosterHealthReadModel> hosterRows = [];

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<HosterHealthReadModel> HosterHealth { get; set; } = [];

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

    private string ChartHeight => $"{Math.Clamp(hosterRows.Count * 42 + 96, 260, 440)}px";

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
            .Reverse()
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
}
