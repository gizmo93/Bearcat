using Bearcat.Domain.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleaseCollections.LinkCrypterAddition;

public class ReleaseCollectionLinkCrypterAdditionPreviewTest
{
    [Test]
    public void Create_CandidatesInEveryState_CountsDistinctUploadSlotsAndReleaseCollections()
    {
        // Arrange
        IReadOnlyList<CollectionLinkCrypterAdditionCandidate> uploadConfigCandidates =
        [
            CreateCandidate(
                uploadConfigId: 1,
                collectionUploadSlotId: 100,
                releaseCollectionId: 10
            ),
            CreateCandidate(
                uploadConfigId: 2,
                collectionUploadSlotId: 100,
                releaseCollectionId: 10
            ),
            CreateCandidate(
                uploadConfigId: 3,
                collectionUploadSlotId: 100,
                releaseCollectionId: 10,
                isVideoUploadSource: true
            ),
            CreateCandidate(
                uploadConfigId: 4,
                collectionUploadSlotId: 101,
                releaseCollectionId: 10
            ),
            CreateCandidate(
                uploadConfigId: 5,
                collectionUploadSlotId: 110,
                releaseCollectionId: 11
            ),
            CreateCandidate(
                uploadConfigId: 6,
                collectionUploadSlotId: 120,
                releaseCollectionId: 12,
                uploadSlotHasLinkCrypter: true
            ),
            CreateCandidate(
                uploadConfigId: 7,
                collectionUploadSlotId: 120,
                releaseCollectionId: 12,
                uploadSlotHasLinkCrypter: true
            ),
            CreateCandidate(
                uploadConfigId: 8,
                collectionUploadSlotId: 130,
                releaseCollectionId: 13,
                isVideoUploadSource: true
            ),
        ];

        // Act
        var preview = ReleaseCollectionLinkCrypterAdditionPreview.Create(uploadConfigCandidates);

        // Assert
        preview.ShouldBe(
            new ReleaseCollectionLinkCrypterAdditionPreview(
                AffectedReleaseCollectionCount: 2,
                UploadSlotCountToExtend: 3,
                SkippedAlreadyPresentUploadSlotCount: 1,
                SkippedVideoUploadConfigCount: 2
            )
        );
    }

    private static CollectionLinkCrypterAdditionCandidate CreateCandidate(
        int uploadConfigId,
        int collectionUploadSlotId,
        int releaseCollectionId,
        bool isVideoUploadSource = false,
        bool uploadSlotHasLinkCrypter = false
    )
    {
        return new CollectionLinkCrypterAdditionCandidate(
            UploadConfigId: uploadConfigId,
            CollectionUploadSlotId: collectionUploadSlotId,
            ReleaseCollectionId: releaseCollectionId,
            IsVideoUploadSource: isVideoUploadSource,
            UploadSlotHasLinkCrypter: uploadSlotHasLinkCrypter
        );
    }
}
