namespace Bearcat.Media.BluRay;

public record BluRayPlaylist(string FileName, IReadOnlyList<string> ClipNames, TimeSpan Duration);
