namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record PostingActivityDayReadModel(
    DateOnly Day,
    int PostedCount,
    int UpdatedCount,
    int FailedCount,
    int ThreadSelectionNeededCount
);
