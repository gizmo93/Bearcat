using Bearcat.Domain.Entities;
using Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters.Repositories;
using Bearcat.Domain.UseCases.ManageUploadConfigs.UploadSources;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters;

public class UploadConfigLinkCrypterService(IUploadConfigLinkCrypterWriteRepository repository)
{
    public async Task CreateAsync(
        int uploadConfigId,
        int linkCrypterRegistrationId,
        string? password,
        bool enableCaptcha = true,
        bool enableContainerDownload = true,
        bool enableClickAndLoad = true,
        LinkCrypterContainerScope containerScope = LinkCrypterContainerScope.Release,
        CancellationToken cancellationToken = default
    )
    {
        EnsureScopeCanBeManagedFromUploadConfig(containerScope);

        var uploadSource = await repository.GetUploadSourceOfUploadConfigAsync(
            uploadConfigId,
            cancellationToken
        );

        if (uploadSource == UploadSource.VideoFiles)
        {
            throw new InvalidUploadSourceException(
                "Link crypters cannot be added to video upload configurations."
            );
        }

        if (
            await repository.HasLinkCrypterOfSameScopeKindAsync(
                uploadConfigId: uploadConfigId,
                linkCrypterRegistrationId: linkCrypterRegistrationId,
                containerScope: containerScope,
                cancellationToken: cancellationToken
            )
        )
        {
            throw new LinkCrypterRegistrationAlreadyUsedException(
                "The upload configuration already uses this link crypter for this kind of container scope."
            );
        }

        var uploadConfigLinkCrypter = new UploadConfigLinkCrypter
        {
            UploadConfigId = uploadConfigId,
            LinkCrypterRegistrationId = linkCrypterRegistrationId,
            Password = CleanPassword(password),
            EnableCaptcha = enableCaptcha,
            EnableContainerDownload = enableContainerDownload,
            EnableClickAndLoad = enableClickAndLoad,
            ContainerScope = containerScope,
        };

        repository.Add(uploadConfigLinkCrypter);
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var uploadConfigLinkCrypter = await repository.GetByIdAsync(id, cancellationToken);
        EnsureScopeCanBeManagedFromUploadConfig(uploadConfigLinkCrypter.ContainerScope);
        repository.Remove(uploadConfigLinkCrypter);
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        int id,
        string? password,
        bool enableCaptcha = true,
        bool enableContainerDownload = true,
        bool enableClickAndLoad = true,
        LinkCrypterContainerScope containerScope = LinkCrypterContainerScope.Release,
        CancellationToken cancellationToken = default
    )
    {
        var uploadConfigLinkCrypter = await repository.GetByIdAsync(id, cancellationToken);
        EnsureScopeCanBeManagedFromUploadConfig(uploadConfigLinkCrypter.ContainerScope);
        EnsureScopeCanBeManagedFromUploadConfig(containerScope);
        uploadConfigLinkCrypter.ContainerScope = containerScope;
        uploadConfigLinkCrypter.Password = CleanPassword(password);
        uploadConfigLinkCrypter.EnableCaptcha = enableCaptcha;
        uploadConfigLinkCrypter.EnableContainerDownload = enableContainerDownload;
        uploadConfigLinkCrypter.EnableClickAndLoad = enableClickAndLoad;
        await repository.SaveChangesAsync(cancellationToken);
    }

    public static string? CleanPassword(string? password)
    {
        return string.IsNullOrWhiteSpace(password) ? null : password;
    }

    private static void EnsureScopeCanBeManagedFromUploadConfig(
        LinkCrypterContainerScope containerScope
    )
    {
        if (containerScope is LinkCrypterContainerScope.ReleaseCollection)
        {
            throw new InvalidOperationException(
                "Collection scoped link crypters are managed through release templates."
            );
        }
    }
}
