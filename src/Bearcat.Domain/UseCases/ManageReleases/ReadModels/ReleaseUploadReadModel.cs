using Bearcat.Domain.UseCases.ManageUploads.ReadModels;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageReleases.ReadModels;

public record ReleaseUploadReadModel(
    int UploadId,
    string UploadConfigName,
    string? HosterRegistrationName,
    string? HosterAccountPoolName,
    DateTime CreatedAt,
    DateTime? UploadedAt,
    UploadState UploadState,
    OnlineState OnlineState,
    DateTime? PrioritizedAt,
    DateTime? NotFullyOnlineSince,
    int LinkCount,
    int ContainerCount,
    bool CanCreateReupload,
    bool CanBePrioritized,
    bool HosterHasUnreadableSecrets,
    IReadOnlyList<string> ErrorMessages,
    int FailedContainerCount,
    UploadFileErrorSummary FileErrors
);
