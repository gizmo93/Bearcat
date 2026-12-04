using Bearcat.Abstractions.NfoDatabase;
using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;
using Bearcat.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using DomainReleaseNfo = Bearcat.Domain.Entities.ReleaseNfo;

namespace Bearcat.Domain.UseCases.ManageReleases.ReleaseInfoResolution;

public class ReleaseNfoResolver(
    INfoDatabaseFactory nfoDatabaseFactory,
    ILogger<ReleaseNfoResolver> logger
)
{
    public async Task<bool> TryResolveAndAttachNfoAsync(
        Release release,
        IReadOnlyList<ActiveNfoDatabaseRegistrationReadModel> registrations,
        CancellationToken cancellationToken
    )
    {
        if (release.ReleaseNfo is { IsGenerated: false })
        {
            return false;
        }

        var localNfo = await ReleaseNfoService.GetLocalNfoAsync(release.ReleaseFolderPath);

        if (localNfo is not null && !IsGeneratedNfoContent(release, localNfo.Content))
        {
            AttachNfo(release, localNfo.FileName, localNfo.Content);
            return true;
        }

        return await TryResolveNfoAsync(
            release: release,
            registrations: registrations,
            overwriteLocalNfoFile: localNfo is not null,
            cancellationToken: cancellationToken
        );
    }

    private async Task<bool> TryResolveNfoAsync(
        Release release,
        IReadOnlyList<ActiveNfoDatabaseRegistrationReadModel> registrations,
        bool overwriteLocalNfoFile,
        CancellationToken cancellationToken
    )
    {
        var nfoProviders = GetNfoProvidersInResolutionOrder(registrations);

        foreach (var (registration, nfoDatabase, nfoProvider) in nfoProviders)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var config = nfoDatabase.DeserializeConfig(registration.SerializedConfig);

                var nfo = await nfoProvider.GetReleaseNfoAsync(
                    config: config,
                    dirname: release.ReleaseInfo?.ReleaseName ?? release.Name,
                    cancellationToken: cancellationToken
                );

                if (nfo is null)
                {
                    continue;
                }

                AttachNfo(release, nfo.FileName, nfo.Content);

                logger.LogInformation(
                    "Resolved NFO for release {ReleaseName} using {NfoDatabase}",
                    release.Name,
                    registration.NfoDatabaseClassName
                );

                await SaveNfoFileToDiskAsync(
                    release: release,
                    fileName: nfo.FileName,
                    content: nfo.Content,
                    overwrite: overwriteLocalNfoFile,
                    cancellationToken: cancellationToken
                );

                return true;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Failed to resolve NFO for release {ReleaseName} using {NfoDatabase}",
                    release.Name,
                    registration.NfoDatabaseClassName
                );
            }
        }

        return false;
    }

    private List<NfoProviderRegistration> GetNfoProvidersInResolutionOrder(
        IReadOnlyList<ActiveNfoDatabaseRegistrationReadModel> registrations
    )
    {
        var nfoProviders = new List<NfoProviderRegistration>();

        foreach (var registration in registrations)
        {
            var nfoDatabase = nfoDatabaseFactory.Get(registration.NfoDatabaseClassName);

            if (nfoDatabase is INfoProvider nfoProvider)
            {
                nfoProviders.Add(
                    new NfoProviderRegistration(registration, nfoDatabase, nfoProvider)
                );
            }
        }

        return nfoProviders
            .OrderBy(entry => entry.NfoProvider.NfoResolutionPriority)
            .ThenBy(entry => entry.Registration.NfoDatabaseClassName)
            .ToList();
    }

    private static bool IsGeneratedNfoContent(Release release, string content)
    {
        return release.ReleaseNfo is { IsGenerated: true }
            && NormalizeNfoContent(release.ReleaseNfo.Content) == NormalizeNfoContent(content);
    }

    private static string NormalizeNfoContent(string content)
    {
        return content.ReplaceLineEndings("\n").Trim();
    }

    private static void AttachNfo(Release release, string fileName, string content)
    {
        if (release.ReleaseNfo is null)
        {
            release.ReleaseNfo = new DomainReleaseNfo { FileName = fileName, Content = content };
        }
        else
        {
            release.ReleaseNfo.FileName = fileName;
            release.ReleaseNfo.Content = content;
            release.ReleaseNfo.IsGenerated = false;
        }

        ReleaseExternalIdentifierService.SyncImdbIds(
            release: release,
            source: ExternalIdentifierSource.Nfo,
            values: [content]
        );
        ReleaseExternalIdentifierService.SyncSteamAppIds(
            release: release,
            source: ExternalIdentifierSource.Nfo,
            values: [content]
        );
    }

    private async Task SaveNfoFileToDiskAsync(
        Release release,
        string fileName,
        string content,
        bool overwrite,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var result = await ReleaseNfoService.SaveNfoFileAsync(
                releaseFolderPath: release.ReleaseFolderPath,
                fileName: fileName,
                releaseName: release.Name,
                content: content,
                overwrite: overwrite,
                cancellationToken: cancellationToken
            );

            if (result is ReleaseNfoFileSaveResult.Saved)
            {
                logger.LogInformation("Saved NFO file for release {ReleaseName}", release.Name);
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            logger.LogWarning(
                exception,
                "Failed to save NFO file for release {ReleaseName}",
                release.Name
            );
        }
    }

    private sealed record NfoProviderRegistration(
        ActiveNfoDatabaseRegistrationReadModel Registration,
        INfoDatabase NfoDatabase,
        INfoProvider NfoProvider
    );
}
