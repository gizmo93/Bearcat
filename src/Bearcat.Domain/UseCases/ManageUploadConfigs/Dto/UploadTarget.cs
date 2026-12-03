namespace Bearcat.Domain.UseCases.ManageUploadConfigs.Dto;

public sealed record UploadTarget
{
    private UploadTarget(int? hosterRegistrationId, int? hosterAccountPoolId)
    {
        HosterRegistrationId = hosterRegistrationId;
        HosterAccountPoolId = hosterAccountPoolId;
    }

    public int? HosterRegistrationId { get; }

    public int? HosterAccountPoolId { get; }

    public static UploadTarget CreateForHosterRegistration(int hosterRegistrationId) =>
        new(hosterRegistrationId, null);

    public static UploadTarget CreateForHosterAccountPool(int hosterAccountPoolId) =>
        new(null, hosterAccountPoolId);

    public static UploadTarget FromIds(int? hosterRegistrationId, int? hosterAccountPoolId) =>
        hosterAccountPoolId is { } existingHosterAccountPoolId
            ? CreateForHosterAccountPool(existingHosterAccountPoolId)
            : CreateForHosterRegistration(hosterRegistrationId!.Value);
}
