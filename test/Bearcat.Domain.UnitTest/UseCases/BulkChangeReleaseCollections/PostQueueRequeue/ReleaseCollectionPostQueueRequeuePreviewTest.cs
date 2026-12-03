using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.PostQueueRequeue.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleaseCollections.PostQueueRequeue;

public class ReleaseCollectionPostQueueRequeuePreviewTest
{
    [Test]
    public void Create_CandidatesInEveryState_CountsEachReleaseCollectionOnceBySkipReason()
    {
        // Arrange
        IReadOnlyList<ReleaseCollectionPostQueueRequeueCandidate> candidates =
        [
            new(ReleaseCollectionId: 1, IsPosted: true, HasCompletedUpload: true),
            new(ReleaseCollectionId: 2, IsPosted: true, HasCompletedUpload: true),
            new(ReleaseCollectionId: 3, IsPosted: false, HasCompletedUpload: true),
            new(ReleaseCollectionId: 4, IsPosted: false, HasCompletedUpload: false),
            new(ReleaseCollectionId: 5, IsPosted: true, HasCompletedUpload: false),
        ];

        // Act
        var preview = ReleaseCollectionPostQueueRequeuePreview.Create(candidates);

        // Assert
        preview.ShouldBe(
            new ReleaseCollectionPostQueueRequeuePreview(
                ReleaseCollectionCountToRequeue: 2,
                SkippedNeverPostedReleaseCollectionCount: 2,
                SkippedWithoutCompletedUploadReleaseCollectionCount: 1
            )
        );
    }
}
