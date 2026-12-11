namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record HosterHealthReadModel(
    int HosterRegistrationId,
    string HosterName,
    bool IsActive,
    bool RequiresCaptchaVerification,
    bool HasUnreadableSecrets,
    int OnlineCount,
    int PartiallyOnlineCount,
    int OfflineCount,
    int UnknownCount,
    int FailedUploadCount
);
