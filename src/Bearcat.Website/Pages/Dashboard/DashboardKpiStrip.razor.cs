using System.Globalization;
using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.UseCases.ManageReleases.Dto;
using Bearcat.Domain.UseCases.ManageUploads.Dto;
using Bearcat.Domain.ValueObjects;
using Bearcat.Website.Pages.ManageReleases;
using Bearcat.Website.Pages.ManageUploads;
using Bearcat.Website.Shared;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardKpiStrip
{
    [Parameter]
    [EditorRequired]
    public DashboardDataSnapshot Data { get; set; } = DashboardDataSnapshot.Empty;

    [Parameter]
    public bool IsAllTime { get; set; }

    private int TotalReleases => Data.ReleaseOnlineStateSummary.TotalReleaseCount;

    private int OnlineCount => GetReleaseStateCount(OnlineState.Online);

    private int PartiallyOnlineCount => GetReleaseStateCount(OnlineState.PartiallyOnline);

    private int OfflineCount => GetReleaseStateCount(OnlineState.Offline);

    private long CurrentOnlineVolumeBytes =>
        Data.OnlineVolumePerDay.Count > 0 ? Data.OnlineVolumePerDay[^1].OnlineBytes : 0L;

    private IReadOnlyList<OnlineVolumeByHosterDayReadModel> CurrentOnlineVolumeByHoster
    {
        get
        {
            if (Data.OnlineVolumeByHosterPerDay.Count == 0)
            {
                return [];
            }

            var latestDay = Data.OnlineVolumeByHosterPerDay[^1].Day;

            return Data
                .OnlineVolumeByHosterPerDay.Where(entry =>
                    entry.Day == latestDay && entry.OnlineBytes > 0
                )
                .OrderByDescending(entry => entry.OnlineBytes)
                .ThenBy(entry => entry.HosterName, StringComparer.CurrentCulture)
                .ToList();
        }
    }

    private double OnlinePercentage =>
        TotalReleases == 0 ? 0 : Math.Round(OnlineCount * 100.0 / TotalReleases, 1);

    private string OnlinePercentageLabel =>
        TotalReleases == 0
            ? "—"
            : $"{OnlinePercentage.ToString("0.0", CultureInfo.CurrentCulture)}%";

    private string OnlineProgressIndicatorClass =>
        TotalReleases == 0
            ? "bg-muted-foreground/40"
            : OnlinePercentage switch
            {
                >= 90 => "bg-emerald-500",
                >= 70 => "bg-amber-500",
                _ => "bg-destructive",
            };

    private string OnlineHealthHref =>
        OfflineCount > 0
            ? ReleaseSearchUrl.Build(
                new ReleaseSearchQuery(OnlineState: OnlineState.Offline),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
            : "/releases";

    private int CompletedUploadCount => Data.UploadOutcomesPerDay.Sum(day => day.CompletedCount);

    private int FailedUploadInRangeCount => Data.UploadOutcomesPerDay.Sum(day => day.FailedCount);

    private long TotalUploadVolumeBytes => Data.UploadVolumePerDay.Sum(day => day.TotalBytes);

    private string? UploadSuccessRateLabel
    {
        get
        {
            var finished = CompletedUploadCount + FailedUploadInRangeCount;

            return finished == 0
                ? null
                : (CompletedUploadCount * 100.0 / finished).ToString(
                    "0.0",
                    CultureInfo.CurrentCulture
                );
        }
    }

    private string UploadsHref =>
        FailedUploadInRangeCount > 0
            ? UploadSearchUrl.Build(
                new UploadSearchQuery(UploadState: UploadState.Failed),
                page: 1,
                pageSize: SearchUrlParameters.DefaultPageSize
            )
            : "/uploads";

    private int PostedCount => Data.PostingActivityPerDay.Sum(day => day.PostedCount);

    private int UpdatedCount => Data.PostingActivityPerDay.Sum(day => day.UpdatedCount);

    private int FailedPostingCount => Data.PostingActivityPerDay.Sum(day => day.FailedCount);

    private int SuccessfulPostingCount => PostedCount + UpdatedCount;

    private int TotalIssueCount
    {
        get
        {
            var attention = Data.Attention;
            return attention.FailedUploadCount
                + attention.FailedArchiveCount
                + attention.FailedLinkCrypterContainerCount
                + attention.ActiveForumPostingFailureCount
                + attention.FailedQualityGateReleaseCount
                + attention.CaptchaRequiredHosterCount
                + attention.UnreadableSecretsHosterCount
                + attention.FailedBackgroundTaskCount
                + attention.FailedRemoteSourceDownloadCount;
        }
    }

    private IReadOnlyList<AttentionLinkItem> AttentionItems
    {
        get
        {
            var attention = Data.Attention;
            var items = new List<AttentionLinkItem>();

            if (attention.FailedUploadCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueFailedUploads",
                            attention.FailedUploadCount.ToString("N0", CultureInfo.CurrentCulture)
                        ],
                        UploadSearchUrl.Build(
                            new UploadSearchQuery(UploadState: UploadState.Failed),
                            page: 1,
                            pageSize: SearchUrlParameters.DefaultPageSize
                        )
                    )
                );
            }

            if (attention.FailedArchiveCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueFailedArchives",
                            attention.FailedArchiveCount.ToString("N0", CultureInfo.CurrentCulture)
                        ],
                        "/archives"
                    )
                );
            }

            if (attention.FailedLinkCrypterContainerCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueLinkCrypterErrors",
                            attention.FailedLinkCrypterContainerCount.ToString(
                                "N0",
                                CultureInfo.CurrentCulture
                            )
                        ],
                        ReleaseSearchUrl.Build(
                            new ReleaseSearchQuery(
                                FailureKind: ReleaseFailureKind.LinkCrypterContainerFailed
                            ),
                            page: 1,
                            pageSize: SearchUrlParameters.DefaultPageSize
                        )
                    )
                );
            }

            if (attention.ActiveForumPostingFailureCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssuePostingFailures",
                            attention.ActiveForumPostingFailureCount.ToString(
                                "N0",
                                CultureInfo.CurrentCulture
                            )
                        ],
                        $"/posting-activity?kind={ForumPostingActivityKind.PostFailed}"
                    )
                );
            }

            if (attention.FailedQualityGateReleaseCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueQualityGateFailed",
                            attention.FailedQualityGateReleaseCount.ToString(
                                "N0",
                                CultureInfo.CurrentCulture
                            )
                        ],
                        "/quality-issues"
                    )
                );
            }

            var hosterIssues =
                attention.CaptchaRequiredHosterCount + attention.UnreadableSecretsHosterCount;
            if (hosterIssues > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueHosterIssues",
                            hosterIssues.ToString("N0", CultureInfo.CurrentCulture)
                        ],
                        "/hoster-registrations"
                    )
                );
            }

            if (attention.FailedBackgroundTaskCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueBackgroundTasks",
                            attention.FailedBackgroundTaskCount.ToString(
                                "N0",
                                CultureInfo.CurrentCulture
                            )
                        ],
                        "/background-tasks"
                    )
                );
            }

            if (attention.FailedRemoteSourceDownloadCount > 0)
            {
                items.Add(
                    new AttentionLinkItem(
                        L[
                            "DashboardIssueRemoteDownloads",
                            attention.FailedRemoteSourceDownloadCount.ToString(
                                "N0",
                                CultureInfo.CurrentCulture
                            )
                        ],
                        "/remote-source-downloads"
                    )
                );
            }

            return items;
        }
    }

    private int GetReleaseStateCount(OnlineState state)
    {
        return Data.ReleaseOnlineStateSummary.Counts.FirstOrDefault(count =>
            count.OnlineState == state
        )?.ReleaseCount
            ?? 0;
    }

    private sealed record AttentionLinkItem(string Label, string Href);
}
