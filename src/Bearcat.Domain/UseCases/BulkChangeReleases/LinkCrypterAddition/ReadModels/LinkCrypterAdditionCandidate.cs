namespace Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;

public sealed record LinkCrypterAdditionCandidate(
    int Id,
    int ReleaseId,
    bool IsVideoUploadSource,
    bool IsCollectionSlot,
    bool IsAlreadyPresent,
    bool HasDifferentAllHostersSettings
)
{
    public LinkCrypterAdditionSkipReason? GetSkipReason()
    {
        if (IsVideoUploadSource)
        {
            return LinkCrypterAdditionSkipReason.VideoUploadSource;
        }

        if (IsCollectionSlot)
        {
            return LinkCrypterAdditionSkipReason.CollectionSlot;
        }

        if (IsAlreadyPresent)
        {
            return LinkCrypterAdditionSkipReason.AlreadyPresent;
        }

        if (HasDifferentAllHostersSettings)
        {
            return LinkCrypterAdditionSkipReason.DifferentAllHostersSettings;
        }

        return null;
    }
}
