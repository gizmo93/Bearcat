namespace Bearcat.Domain.UseCases.Dashboard.ReadModels;

public sealed record UploadVolumeDayReadModel(DateOnly Day, long TotalBytes);
