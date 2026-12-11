using Bearcat.Domain.UseCases.Dashboard.Repositories;
using Bearcat.Domain.UseCases.ManageArchiveStorageFolders;
using Bearcat.Website.ScopedOperations;
using BlazorBlueprint.Components;
using TimeProvider = Bearcat.Domain.Shared.TimeProvider;

namespace Bearcat.Website.Pages.Dashboard;

public partial class DashboardPage(
    IScopedOperationRunner operationRunner,
    TimeProvider timeProvider
)
{
    private DashboardDataSnapshot data = DashboardDataSnapshot.Empty;
    private DashboardDateRangePreset? activePreset = DashboardDateRangePreset.Last30Days;
    private DateRange? dateRange;
    private bool isLoading;

    protected override async Task OnInitializedAsync()
    {
        dateRange = BuildPresetRange(DashboardDateRangePreset.Last30Days);
        await LoadAsync();
    }

    private async Task RefreshAsync()
    {
        await LoadAsync();
    }

    private async Task OnPresetChangedAsync(DashboardDateRangePreset? preset)
    {
        if (preset is null || preset == activePreset)
        {
            return;
        }

        activePreset = preset;
        dateRange = BuildPresetRange(preset.Value);
        await LoadAsync();
    }

    private async Task OnDateRangeChangedAsync(DateRange? value)
    {
        dateRange = value;
        activePreset = value is null ? DashboardDateRangePreset.AllTime : null;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;

        try
        {
            var from = dateRange is null ? (DateOnly?)null : DateOnly.FromDateTime(dateRange.Start);
            var to = dateRange is null ? (DateOnly?)null : DateOnly.FromDateTime(dateRange.End);
            var asOfDate = DateOnly.FromDateTime(timeProvider.GetLocalNow());

            data = await operationRunner.RunAsync(
                async (
                    IDashboardReadRepository repository,
                    ArchiveStorageFolderService storageFolderService
                ) =>
                {
                    var uploadsPerDay = await repository.GetUploadsPerDayAsync(from, to);
                    var uploadVolumePerDay = await repository.GetUploadVolumePerDayAsync(from, to);
                    var onlineVolumePerDay = await repository.GetOnlineVolumeOverTimeAsync(
                        from,
                        to,
                        asOfDate
                    );
                    var onlineVolumeByHosterPerDay =
                        await repository.GetOnlineVolumeOverTimeByHosterAsync(
                            from,
                            to,
                            asOfDate,
                            CancellationToken.None
                        );
                    var uploadOutcomesPerDay = await repository.GetUploadOutcomesPerDayAsync(
                        from,
                        to
                    );
                    var releasesCreatedPerDay = await repository.GetReleasesCreatedPerDayAsync(
                        from,
                        to
                    );
                    var releaseOnlineStateSummary =
                        await repository.GetReleaseOnlineStateSummaryAsync();
                    var releaseDistribution = await repository.GetReleaseDistributionAsync();
                    var hosterHealth = await repository.GetHosterHealthAsync();
                    var postingActivityPerDay = await repository.GetPostingActivityPerDayAsync(
                        from,
                        to
                    );
                    var topReleases = await repository.GetTopReleasesByDownloadsAsync();
                    var recentPostingActivities =
                        await repository.GetRecentPostingActivitiesAsync();
                    var attention = await repository.GetAttentionSummaryAsync();
                    var storageFolders =
                        await storageFolderService.GetAllWithAvailableFreeSpaceAsync();

                    return new DashboardDataSnapshot(
                        uploadsPerDay,
                        uploadVolumePerDay,
                        onlineVolumePerDay,
                        onlineVolumeByHosterPerDay,
                        uploadOutcomesPerDay,
                        releasesCreatedPerDay,
                        releaseOnlineStateSummary,
                        releaseDistribution,
                        hosterHealth,
                        postingActivityPerDay,
                        topReleases,
                        recentPostingActivities,
                        attention,
                        storageFolders
                    );
                }
            );
        }
        finally
        {
            isLoading = false;
        }
    }

    private DateRange? BuildPresetRange(DashboardDateRangePreset preset)
    {
        var today = timeProvider.GetLocalNow().Date;

        return preset switch
        {
            DashboardDateRangePreset.Last7Days => new DateRange(today.AddDays(-6), today),
            DashboardDateRangePreset.Last30Days => new DateRange(today.AddDays(-29), today),
            DashboardDateRangePreset.Last90Days => new DateRange(today.AddDays(-89), today),
            DashboardDateRangePreset.AllTime => null,
            _ => null,
        };
    }
}
