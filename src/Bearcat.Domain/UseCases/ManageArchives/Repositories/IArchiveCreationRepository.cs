using Bearcat.Domain.Entities;

namespace Bearcat.Domain.UseCases.ManageArchives.Repositories;

public interface IArchiveCreationRepository
{
    Task<IReadOnlyList<Upload>> GetUploadsWithoutArchiveAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Upload>> GetUploadsWithoutArchiveAsync(
        IReadOnlyList<int> uploadIds,
        CancellationToken cancellationToken
    );

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    void Add(Archive archive);

    Task<Archive?> GetPossibleAssignableArchiveAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    );

    Task<bool> HasCompletedUploadForHosterAsync(
        int archiveConfigId,
        string hosterClassName,
        CancellationToken cancellationToken
    );

    Task<bool> HasActiveUploadAsync(int archiveId, CancellationToken cancellationToken);

    Task<IReadOnlyList<int>> GetUsedArchiveFileSizesMbAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<string>> GetKnownArchiveFileHashesAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    );

    Task<bool> LastArchiveHasFilesWithoutHashAsync(
        int archiveConfigId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<Archive>> GetInterruptedArchivesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Archive>> GetCreationFailedArchivesWithWaitingUploadsAsync(
        CancellationToken cancellationToken
    );

    Task<Archive> GetArchiveWithUploadsAsync(int archiveId, CancellationToken cancellationToken);

    void Remove(Archive archive);
}
