using Bearcat.Domain.UseCases.BulkChangeReleases.LinkCrypterAddition.ReadModels;
using Shouldly;

namespace Bearcat.Domain.UnitTest.UseCases.BulkChangeReleases.LinkCrypterAddition;

public class ReleaseLinkCrypterAdditionPreviewTest
{
    [Test]
    public void Create_CandidatesInEveryState_CountsPerSkipReasonAndDistinctAffectedReleases()
    {
        // Arrange
        IReadOnlyList<LinkCrypterAdditionCandidate> uploadConfigCandidates =
        [
            CreateCandidate(id: 1, releaseId: 10),
            CreateCandidate(id: 2, releaseId: 10),
            CreateCandidate(id: 3, releaseId: 11),
            CreateCandidate(id: 4, releaseId: 12, isVideoUploadSource: true),
            CreateCandidate(id: 5, releaseId: 13, isCollectionSlot: true),
            CreateCandidate(id: 6, releaseId: 14, isAlreadyPresent: true),
            CreateCandidate(id: 7, releaseId: 14, isAlreadyPresent: true),
            CreateCandidate(id: 8, releaseId: 15, hasDifferentAllHostersSettings: true),
        ];

        // Act
        var preview = ReleaseLinkCrypterAdditionPreview.Create(uploadConfigCandidates);

        // Assert
        preview.ShouldBe(
            new ReleaseLinkCrypterAdditionPreview(
                AffectedReleaseCount: 2,
                UploadConfigCountToExtend: 3,
                SkippedVideoUploadConfigCount: 1,
                SkippedCollectionSlotUploadConfigCount: 1,
                SkippedAlreadyPresentUploadConfigCount: 2,
                SkippedDifferentSettingsUploadConfigCount: 1
            )
        );
    }

    private static LinkCrypterAdditionCandidate CreateCandidate(
        int id,
        int releaseId,
        bool isVideoUploadSource = false,
        bool isCollectionSlot = false,
        bool isAlreadyPresent = false,
        bool hasDifferentAllHostersSettings = false
    )
    {
        return new LinkCrypterAdditionCandidate(
            Id: id,
            ReleaseId: releaseId,
            IsVideoUploadSource: isVideoUploadSource,
            IsCollectionSlot: isCollectionSlot,
            IsAlreadyPresent: isAlreadyPresent,
            HasDifferentAllHostersSettings: hasDifferentAllHostersSettings
        );
    }
}
