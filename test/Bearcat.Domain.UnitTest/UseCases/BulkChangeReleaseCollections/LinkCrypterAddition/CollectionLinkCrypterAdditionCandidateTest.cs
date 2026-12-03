using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition;

public class CollectionLinkCrypterAdditionCandidateTest
{
    [TestCase(true, true, CollectionLinkCrypterAdditionSkipReason.VideoUploadSource)]
    [TestCase(false, true, CollectionLinkCrypterAdditionSkipReason.UploadSlotAlreadyHasLinkCrypter)]
    [TestCase(false, false, null)]
    public void GetSkipReason_Facts_ReturnsReasonWithHighestPriority(
        bool isVideoUploadSource,
        bool uploadSlotHasLinkCrypter,
        CollectionLinkCrypterAdditionSkipReason? expectedSkipReason
    )
    {
        // Arrange
        var candidate = new CollectionLinkCrypterAdditionCandidate(
            UploadConfigId: 1,
            CollectionUploadSlotId: 1,
            ReleaseCollectionId: 1,
            IsVideoUploadSource: isVideoUploadSource,
            UploadSlotHasLinkCrypter: uploadSlotHasLinkCrypter
        );

        // Act
        var skipReason = candidate.GetSkipReason();

        // Assert
        skipReason.ShouldBe(expectedSkipReason);
    }
}
