using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.Dto;

public sealed record ReleaseLinkCrypterAdditionRequest(
    int LinkCrypterRegistrationId,
    LinkCrypterContainerScope ContainerScope,
    string? Password,
    bool EnableCaptcha,
    bool EnableContainerDownload,
    bool EnableClickAndLoad,
    string? HosterClassName,
    bool RequeueAffectedReleases
)
{
    public string? GetUploadConfigPassword() =>
        UploadConfigLinkCrypterService.CleanPassword(Password);

    public UploadConfigLinkCrypter CreateUploadConfigLinkCrypter(int uploadConfigId)
    {
        return new UploadConfigLinkCrypter
        {
            UploadConfigId = uploadConfigId,
            LinkCrypterRegistrationId = LinkCrypterRegistrationId,
            ContainerScope = ContainerScope,
            Password = GetUploadConfigPassword(),
            EnableCaptcha = EnableCaptcha,
            EnableContainerDownload = EnableContainerDownload,
            EnableClickAndLoad = EnableClickAndLoad,
        };
    }
}
