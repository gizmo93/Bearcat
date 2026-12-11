namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record OnlineVolumeDayReadModel(DateOnly Day, long OnlineBytes);
