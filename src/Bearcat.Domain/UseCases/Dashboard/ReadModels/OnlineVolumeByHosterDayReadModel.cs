namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record OnlineVolumeByHosterDayReadModel(
    DateOnly Day,
    string HosterName,
    long OnlineBytes
);
