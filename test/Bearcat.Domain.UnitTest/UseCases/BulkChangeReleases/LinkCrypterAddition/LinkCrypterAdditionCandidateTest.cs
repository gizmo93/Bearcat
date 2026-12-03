using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleases.LinkCrypterAddition;

public class LinkCrypterAdditionCandidateTest
{
    [TestCase(true, true, true, true, LinkCrypterAdditionSkipReason.VideoUploadSource)]
    [TestCase(false, true, true, true, LinkCrypterAdditionSkipReason.CollectionSlot)]
    [TestCase(false, false, true, true, LinkCrypterAdditionSkipReason.AlreadyPresent)]
    [TestCase(false, false, false, true, LinkCrypterAdditionSkipReason.DifferentAllHostersSettings)]
    [TestCase(false, false, false, false, null)]
    public void GetSkipReason_Facts_ReturnsReasonWithHighestPriority(
        bool isVideoUploadSource,
        bool isCollectionSlot,
        bool isAlreadyPresent,
        bool hasDifferentAllHostersSettings,
        LinkCrypterAdditionSkipReason? expectedSkipReason
    )
    {
        // Arrange
        var candidate = new LinkCrypterAdditionCandidate(
            Id: 1,
            ReleaseId: 1,
            IsVideoUploadSource: isVideoUploadSource,
            IsCollectionSlot: isCollectionSlot,
            IsAlreadyPresent: isAlreadyPresent,
            HasDifferentAllHostersSettings: hasDifferentAllHostersSettings
        );

        // Act
        var skipReason = candidate.GetSkipReason();

        // Assert
        skipReason.ShouldBe(expectedSkipReason);
    }
}
