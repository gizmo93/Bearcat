using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record ReleaseDistributionReadModel(
    int TotalCollectionCount,
    IReadOnlyList<ReleaseContentTypeCountReadModel> ByContentType,
    IReadOnlyList<ReleaseGroupCountReadModel> ByReleaseGroup
);

public sealed record ReleaseContentTypeCountReadModel(
    ReleaseContentType ContentType,
    int ReleaseCount
);

public sealed record ReleaseGroupCountReadModel(
    int ReleaseGroupId,
    string ReleaseGroupName,
    int ReleaseCount
);
