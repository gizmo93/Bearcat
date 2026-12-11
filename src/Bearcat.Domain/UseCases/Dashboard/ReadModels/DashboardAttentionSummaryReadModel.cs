namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record DashboardAttentionSummaryReadModel(
    int FailedUploadCount,
    int FailedArchiveCount,
    int FailedLinkCrypterContainerCount,
    int TotalLinkCrypterContainerCount,
    int ActiveForumPostingFailureCount,
    int FailedQualityGateReleaseCount,
    int CaptchaRequiredHosterCount,
    int UnreadableSecretsHosterCount,
    int FailedBackgroundTaskCount,
    int EnabledBackgroundTaskCount,
    int TotalBackgroundTaskCount,
    int FailedRemoteSourceDownloadCount,
    int CompletedRemoteSourceDownloadCount,
    long CompletedRemoteSourceDownloadTotalBytes
);
