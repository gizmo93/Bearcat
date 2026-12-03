using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;

public class ReleaseCollectionPostQueueRequeueCandidateTest
{
    [TestCase(false, false, ReleaseCollectionPostQueueRequeueSkipReason.NeverPosted)]
    [TestCase(false, true, ReleaseCollectionPostQueueRequeueSkipReason.NeverPosted)]
    [TestCase(true, false, ReleaseCollectionPostQueueRequeueSkipReason.NoCompletedUpload)]
    [TestCase(true, true, null)]
    public void GetSkipReason_Facts_ReturnsReasonWithHighestPriority(
        bool isPosted,
        bool hasCompletedUpload,
        ReleaseCollectionPostQueueRequeueSkipReason? expectedSkipReason
    )
    {
        // Arrange
        var candidate = new ReleaseCollectionPostQueueRequeueCandidate(
            ReleaseCollectionId: 1,
            IsPosted: isPosted,
            HasCompletedUpload: hasCompletedUpload
        );

        // Act
        var skipReason = candidate.GetSkipReason();

        // Assert
        skipReason.ShouldBe(expectedSkipReason);
    }
}
