using Bearcat.Domain.UseCases.BulkChangeReleases.PostQueueRequeue.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleases.PostQueueRequeue;

public class ReleasePostQueueRequeuePreviewTest
{
    [Test]
    public void Create_CandidatesInEveryState_CountsEachReleaseOnceBySkipReason()
    {
        // Arrange
        IReadOnlyList<ReleasePostQueueRequeueCandidate> candidates =
        [
            new(ReleaseId: 1, IsPosted: true, HasCompletedUpload: true),
            new(ReleaseId: 2, IsPosted: true, HasCompletedUpload: true),
            new(ReleaseId: 3, IsPosted: false, HasCompletedUpload: true),
            new(ReleaseId: 4, IsPosted: false, HasCompletedUpload: false),
            new(ReleaseId: 5, IsPosted: true, HasCompletedUpload: false),
        ];

        // Act
        var preview = ReleasePostQueueRequeuePreview.Create(candidates);

        // Assert
        preview.ShouldBe(
            new ReleasePostQueueRequeuePreview(
                ReleaseCountToRequeue: 2,
                SkippedNeverPostedReleaseCount: 2,
                SkippedWithoutCompletedUploadReleaseCount: 1
            )
        );
    }
}
