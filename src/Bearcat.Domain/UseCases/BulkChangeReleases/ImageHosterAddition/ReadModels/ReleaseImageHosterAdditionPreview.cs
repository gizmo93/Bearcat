namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;

public sealed record ReleaseImageHosterAdditionPreview(
    int ReleaseCountToExtend,
    int SkippedAlreadyPresentReleaseCount
)
{
    public static ReleaseImageHosterAdditionPreview Create(
        IReadOnlyList<ImageHosterAdditionCandidate> candidates
    )
    {
        return new ReleaseImageHosterAdditionPreview(
            ReleaseCountToExtend: candidates.Count(candidate => !candidate.IsAlreadyPresent),
            SkippedAlreadyPresentReleaseCount: candidates.Count(candidate =>
                candidate.IsAlreadyPresent
            )
        );
    }
}
