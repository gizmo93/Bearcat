using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleases.PostQueueRequeue;

public class ReleasePostQueueRequeueCandidateTest
{
    [TestCase(false, false, ReleasePostQueueRequeueSkipReason.NeverPosted)]
    [TestCase(false, true, ReleasePostQueueRequeueSkipReason.NeverPosted)]
    [TestCase(true, false, ReleasePostQueueRequeueSkipReason.NoCompletedUpload)]
    [TestCase(true, true, null)]
    public void GetSkipReason_Facts_ReturnsReasonWithHighestPriority(
        bool isPosted,
        bool hasCompletedUpload,
        ReleasePostQueueRequeueSkipReason? expectedSkipReason
    )
    {
        // Arrange
        var candidate = new ReleasePostQueueRequeueCandidate(
            ReleaseId: 1,
            IsPosted: isPosted,
            HasCompletedUpload: hasCompletedUpload
        );

        // Act
        var skipReason = candidate.GetSkipReason();

        // Assert
        skipReason.ShouldBe(expectedSkipReason);
    }
}
