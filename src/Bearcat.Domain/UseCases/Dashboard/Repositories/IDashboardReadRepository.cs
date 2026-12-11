using Bearcat.Domain.UseCases.Dashboard.ReadModels;

namespace Bearcat.Domain.UseCases.Dashboard.Repositories;

public interface IDashboardReadRepository
{
    Task<IReadOnlyList<UploadDayReadModel>> GetUploadsPerDayAsync(
        DateOnly? uploadedFrom = null,
        DateOnly? uploadedTo = null,
        CancellationToken cancellationToken = default
    );

    Task<ReleaseOnlineStateSummaryReadModel> GetReleaseOnlineStateSummaryAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<UploadVolumeDayReadModel>> GetUploadVolumePerDayAsync(
        DateOnly? uploadedFrom = null,
        DateOnly? uploadedTo = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<OnlineVolumeDayReadModel>> GetOnlineVolumeOverTimeAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<OnlineVolumeByHosterDayReadModel>> GetOnlineVolumeOverTimeByHosterAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        DateOnly? asOfDate = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<UploadOutcomeDayReadModel>> GetUploadOutcomesPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<HosterHealthReadModel>> GetHosterHealthAsync(
        CancellationToken cancellationToken = default
    );

    Task<ReleaseDistributionReadModel> GetReleaseDistributionAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<ReleaseCreatedDayReadModel>> GetReleasesCreatedPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<TopReleaseReadModel>> GetTopReleasesByDownloadsAsync(
        int limit = 8,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<PostingActivityDayReadModel>> GetPostingActivityPerDayAsync(
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<RecentPostingActivityReadModel>> GetRecentPostingActivitiesAsync(
        int limit = 8,
        CancellationToken cancellationToken = default
    );

    Task<DashboardAttentionSummaryReadModel> GetAttentionSummaryAsync(
        CancellationToken cancellationToken = default
    );
}
