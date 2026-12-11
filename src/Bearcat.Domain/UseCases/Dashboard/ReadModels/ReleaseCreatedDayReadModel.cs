namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record ReleaseCreatedDayReadModel(DateOnly Day, int ReleaseCount);
