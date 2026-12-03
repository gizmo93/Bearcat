using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.ReadModels;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Website.Shared.LinkCrypterSettings;

public class LinkCrypterSettingsFormModel
{
    public int? LinkCrypterRegistrationId { get; set; }

    public string? Password { get; set; }

    public LinkCrypterContainerScope ContainerScope { get; set; } =
        LinkCrypterContainerScope.Release;

    public bool EnableCaptcha { get; set; } = true;

    public bool EnableContainerDownload { get; set; } = true;

    public bool EnableClickAndLoad { get; set; } = true;

    public LinkCrypterOptionReadModel? FindSelectedLinkCrypterOption(
        IReadOnlyList<LinkCrypterOptionReadModel> linkCrypterOptions
    )
    {
        return LinkCrypterRegistrationId is null
            ? null
            : linkCrypterOptions.FirstOrDefault(option =>
                option.LinkCrypterRegistrationId == LinkCrypterRegistrationId.Value
            );
    }

    public bool IsCaptchaEnabledFor(LinkCrypterOptionReadModel? linkCrypterOption) =>
        linkCrypterOption?.SupportsCaptcha is true && EnableCaptcha;

    public bool IsContainerDownloadEnabledFor(LinkCrypterOptionReadModel? linkCrypterOption) =>
        linkCrypterOption?.SupportsContainerDownload is true && EnableContainerDownload;

    public bool IsClickAndLoadEnabledFor(LinkCrypterOptionReadModel? linkCrypterOption) =>
        linkCrypterOption?.SupportsClickAndLoad is true && EnableClickAndLoad;

    public void ResetEnableFlagsToSupportOf(LinkCrypterOptionReadModel? linkCrypterOption)
    {
        EnableCaptcha = linkCrypterOption?.SupportsCaptcha is true;
        EnableContainerDownload = linkCrypterOption?.SupportsContainerDownload is true;
        EnableClickAndLoad = linkCrypterOption?.SupportsClickAndLoad is true;
    }
}
