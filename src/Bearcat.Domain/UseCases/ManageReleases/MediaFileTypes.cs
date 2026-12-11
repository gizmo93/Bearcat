namespace Bearcat.Domain.UseCases.ManageReleases;

public static class MediaFileTypes
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv",
        ".mp4",
        ".avi",
        ".m2ts",
        ".ts",
        ".mov",
        ".wmv",
        ".flv",
        ".mpg",
        ".mpeg",
        ".webm",
    };

    private const string DiscImageExtension = ".iso";

    private const string VobSubIndexExtension = ".idx";

    private static readonly HashSet<string> ExternalSubtitleExtensions = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        VobSubIndexExtension,
        ".srt",
        ".ass",
        ".ssa",
        ".sup",
    };

    public static bool IsVideoFile(string filePath)
    {
        return VideoExtensions.Contains(Path.GetExtension(filePath));
    }

    public static bool IsDiscImageFile(string filePath)
    {
        return Path.GetExtension(filePath)
            .Equals(DiscImageExtension, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsExternalSubtitleFile(string filePath)
    {
        return ExternalSubtitleExtensions.Contains(Path.GetExtension(filePath));
    }

    public static bool IsVobSubIndexFile(string filePath)
    {
        return Path.GetExtension(filePath)
            .Equals(VobSubIndexExtension, StringComparison.OrdinalIgnoreCase);
    }
}
