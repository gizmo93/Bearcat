namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record UploadOutcomeDayReadModel(
    DateOnly Day,
    int CompletedCount,
    int FailedCount,
    int CanceledCount
);
