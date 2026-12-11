using Bearcat.Domain.UseCases.Dashboard.ReadModels;
using Bearcat.Domain.UseCases.ManageArchiveStorageFolders.ReadModels;

namespace Bearcat.Website.Pages.Dashboard;

public enum DashboardDateRangePreset
{
    Last7Days,
    Last30Days,
    Last90Days,
    AllTime,
}

public enum UploadActivityChartMode
{
    ByHoster,
    Volume,
    OnlineVolume,
    Outcomes,
    NewReleases,
}

public enum LibraryDistributionChartMode
{
    OnlineState,
    ContentType,
    ReleaseGroups,
}

public sealed record DashboardDataSnapshot(
    IReadOnlyList<UploadDayReadModel> UploadsPerDay,
    IReadOnlyList<UploadVolumeDayReadModel> UploadVolumePerDay,
    IReadOnlyList<OnlineVolumeDayReadModel> OnlineVolumePerDay,
    IReadOnlyList<OnlineVolumeByHosterDayReadModel> OnlineVolumeByHosterPerDay,
    IReadOnlyList<UploadOutcomeDayReadModel> UploadOutcomesPerDay,
    IReadOnlyList<ReleaseCreatedDayReadModel> ReleasesCreatedPerDay,
    ReleaseOnlineStateSummaryReadModel ReleaseOnlineStateSummary,
    ReleaseDistributionReadModel ReleaseDistribution,
    IReadOnlyList<HosterHealthReadModel> HosterHealth,
    IReadOnlyList<PostingActivityDayReadModel> PostingActivityPerDay,
    IReadOnlyList<TopReleaseReadModel> TopReleases,
    IReadOnlyList<RecentPostingActivityReadModel> RecentPostingActivities,
    DashboardAttentionSummaryReadModel Attention,
    IReadOnlyList<ArchiveStorageFolderWithAvailableFreeSpaceReadModel> StorageFolders
)
{
    public static DashboardDataSnapshot Empty { get; } =
        new(
            UploadsPerDay: [],
            UploadVolumePerDay: [],
            OnlineVolumePerDay: [],
            OnlineVolumeByHosterPerDay: [],
            UploadOutcomesPerDay: [],
            ReleasesCreatedPerDay: [],
            ReleaseOnlineStateSummary: new ReleaseOnlineStateSummaryReadModel(0, []),
            ReleaseDistribution: new ReleaseDistributionReadModel(0, [], []),
            HosterHealth: [],
            PostingActivityPerDay: [],
            TopReleases: [],
            RecentPostingActivities: [],
            Attention: new DashboardAttentionSummaryReadModel(
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0
            ),
            StorageFolders: []
        );
}
