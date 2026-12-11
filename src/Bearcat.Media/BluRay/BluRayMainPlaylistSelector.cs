namespace Bearcat.Media.BluRay;

public static class BluRayMainPlaylistSelector
{
    public static BluRayPlaylist SelectMainPlaylist(
        IReadOnlyList<BluRayPlaylist> playlists,
        IReadOnlyDictionary<string, long> clipSizesByName
    )
    {
        return playlists
            .OrderByDescending(playlist => GetLargestClipSizeBytes(playlist, clipSizesByName))
            .ThenByDescending(playlist => playlist.Duration)
            .ThenBy(playlist => playlist.FileName, StringComparer.Ordinal)
            .First();
    }

    private static long GetLargestClipSizeBytes(
        BluRayPlaylist playlist,
        IReadOnlyDictionary<string, long> clipSizesByName
    )
    {
        return playlist
            .ClipNames.Select(clipName => clipSizesByName.GetValueOrDefault(clipName))
            .DefaultIfEmpty(0)
            .Max();
    }
}
