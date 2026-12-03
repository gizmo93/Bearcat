using Bearcat.Domain.ValueObjects;

namespace Bearcat.Website.Shared.BulkActions;

public sealed record LinkCrypterAdditionSettings(
    int LinkCrypterRegistrationId,
    LinkCrypterContainerScope ContainerScope,
    string? Password,
    bool EnableCaptcha,
    bool EnableContainerDownload,
    bool EnableClickAndLoad,
    string? HosterClassName,
    bool RequeueAffectedEntries
);
