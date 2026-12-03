using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.Dto;

public sealed record ReleaseCollectionLinkCrypterAdditionRequest(
    int LinkCrypterRegistrationId,
    string? Password,
    bool EnableCaptcha,
    bool EnableContainerDownload,
    bool EnableClickAndLoad,
    string? HosterClassName,
    bool RequeueAffectedReleaseCollections
)
{
    public UploadConfigLinkCrypter CreateUploadConfigLinkCrypter(int uploadConfigId)
    {
        return new UploadConfigLinkCrypter
        {
            UploadConfigId = uploadConfigId,
            LinkCrypterRegistrationId = LinkCrypterRegistrationId,
            ContainerScope = LinkCrypterContainerScope.ReleaseCollection,
            Password = Password.TrimOrNullWhenWhitespace(),
            EnableCaptcha = EnableCaptcha,
            EnableContainerDownload = EnableContainerDownload,
            EnableClickAndLoad = EnableClickAndLoad,
        };
    }
}
