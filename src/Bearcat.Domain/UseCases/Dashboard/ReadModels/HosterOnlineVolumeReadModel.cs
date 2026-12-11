namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record HosterOnlineVolumeReadModel(
    int HosterRegistrationId,
    string HosterName,
    long OnlineBytes
);
