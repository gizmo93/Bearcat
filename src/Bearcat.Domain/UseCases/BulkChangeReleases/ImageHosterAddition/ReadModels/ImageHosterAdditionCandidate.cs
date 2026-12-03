namespace Bearcat.Domain.UseCases.BulkChangeReleases.ImageHosterAddition.ReadModels;

public sealed record ImageHosterAdditionCandidate(int ReleaseId, bool IsAlreadyPresent);
