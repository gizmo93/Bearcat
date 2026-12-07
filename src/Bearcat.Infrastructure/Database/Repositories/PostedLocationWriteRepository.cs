using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManagePostedLocations.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Bearcat.Infrastructure.Database.Repositories;

public class PostedLocationWriteRepository(IBearcatWriteDbContext dbWrite)
    : IPostedLocationWriteRepository
{
    public async Task<PostedLocation> GetByIdAsync(
        int postedLocationId,
        CancellationToken cancellationToken = default
    )
    {
        return await dbWrite.PostedLocations.FirstAsync(
            location => location.Id == postedLocationId,
            cancellationToken
        );
    }

    public async Task<int?> FindReleasePostedLocationIdByUrlAsync(
        int releaseId,
        string url,
        CancellationToken cancellationToken = default
    )
    {
        return await dbWrite
            .PostedLocations.Where(location =>
                location.ReleaseId == releaseId && location.Url == url
            )
            .OrderBy(location => location.Id)
            .Select(location => (int?)location.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(
        string EntityName,
        string? DistributionSiteRegistrationName
    )> GetEntityNameAndSiteNameAsync(
        int postedLocationId,
        CancellationToken cancellationToken = default
    )
    {
        var names = await dbWrite
            .PostedLocations.Where(location => location.Id == postedLocationId)
            .Select(location => new
            {
                EntityName = location.ReleaseId != null
                    ? location.Release!.Name
                    : location.ReleaseCollection!.Name,
                DistributionSiteRegistrationName = location.DistributionSiteRegistrationId == null
                    ? null
                    : location.DistributionSiteRegistration!.Name,
            })
            .FirstAsync(cancellationToken);

        return (names.EntityName, names.DistributionSiteRegistrationName);
    }

    public async Task DeleteForumPostingFailureAsync(
        int? releaseId,
        int? releaseCollectionId,
        int distributionSiteRegistrationId,
        CancellationToken cancellationToken = default
    )
    {
        await dbWrite
            .ForumPostingFailures.Where(failure =>
                failure.DistributionSiteRegistrationId == distributionSiteRegistrationId
                && failure.ReleaseId == releaseId
                && failure.ReleaseCollectionId == releaseCollectionId
            )
            .ExecuteDeleteAsync(cancellationToken);
    }

    public void Add(PostedLocation postedLocation)
    {
        dbWrite.Add(postedLocation);
    }

    public void Remove(PostedLocation postedLocation)
    {
        dbWrite.Remove(postedLocation);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await dbWrite.SaveChangesAsync(cancellationToken);
    }
}
