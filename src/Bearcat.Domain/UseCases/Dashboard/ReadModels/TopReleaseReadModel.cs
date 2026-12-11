using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record TopReleaseReadModel(
    int ReleaseId,
    string Name,
    ReleaseContentType ContentType,
    OnlineState OnlineState,
    long DownloadCount,
    DateTime CreatedAt
);
