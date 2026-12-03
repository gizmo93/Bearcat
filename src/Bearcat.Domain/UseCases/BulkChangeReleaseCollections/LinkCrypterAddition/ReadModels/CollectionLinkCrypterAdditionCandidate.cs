namespace Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;

public sealed record CollectionLinkCrypterAdditionCandidate(
    int UploadConfigId,
    int CollectionUploadSlotId,
    int ReleaseCollectionId,
    bool IsVideoUploadSource,
    bool UploadSlotHasLinkCrypter
)
{
    public CollectionLinkCrypterAdditionSkipReason? GetSkipReason()
    {
        if (IsVideoUploadSource)
        {
            return CollectionLinkCrypterAdditionSkipReason.VideoUploadSource;
        }

        if (UploadSlotHasLinkCrypter)
        {
            return CollectionLinkCrypterAdditionSkipReason.UploadSlotAlreadyHasLinkCrypter;
        }

        return null;
    }
}
