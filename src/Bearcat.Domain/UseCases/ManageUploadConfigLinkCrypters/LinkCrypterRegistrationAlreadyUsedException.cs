namespace Bearcat.Domain.UseCases.ManageUploadConfigLinkCrypters;

public sealed class LinkCrypterRegistrationAlreadyUsedException(string message)
    : Exception(message);
