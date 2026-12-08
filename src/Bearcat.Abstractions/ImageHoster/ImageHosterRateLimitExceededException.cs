namespace Bearcat.Abstractions.ImageHoster;

public class ImageHosterRateLimitExceededException(string imageHosterName)
    : Exception($"{imageHosterName} rate limit exceeded.")
{
    public string ImageHosterName { get; } = imageHosterName;
}
