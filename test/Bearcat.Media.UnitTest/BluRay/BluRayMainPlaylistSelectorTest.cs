using Bearcat.Media.BluRay;
using Shouldly;

namespace Bearcat.Media.UnitTest.BluRay;

public class BluRayMainPlaylistSelectorTest
{
    [Test]
    public void SelectMainPlaylist_LongerPlaylistLoopsSmallClip_SelectsPlaylistWithLargestClip()
    {
        // Arrange
        var loopingPlaylist = new BluRayPlaylist(
            FileName: "00071.mpls",
            ClipNames: ["00071"],
            Duration: new TimeSpan(hours: 3, minutes: 37, seconds: 0)
        );
        var moviePlaylist = new BluRayPlaylist(
            FileName: "00021.mpls",
            ClipNames: ["00021"],
            Duration: new TimeSpan(hours: 1, minutes: 35, seconds: 12)
        );
        var clipSizesByName = new Dictionary<string, long>
        {
            ["00021"] = 18874245120,
            ["00071"] = 52428800,
        };

        // Act
        var mainPlaylist = BluRayMainPlaylistSelector.SelectMainPlaylist(
            [loopingPlaylist, moviePlaylist],
            clipSizesByName
        );

        // Assert
        mainPlaylist.ShouldBe(moviePlaylist);
    }

    [Test]
    public void SelectMainPlaylist_PlaylistsShareLargestClip_SelectsLongerPlaylist()
    {
        // Arrange
        var theatricalPlaylist = new BluRayPlaylist(
            FileName: "00020.mpls",
            ClipNames: ["00021"],
            Duration: new TimeSpan(hours: 1, minutes: 35, seconds: 12)
        );
        var extendedPlaylist = new BluRayPlaylist(
            FileName: "00800.mpls",
            ClipNames: ["00021", "00050", "00092"],
            Duration: new TimeSpan(hours: 1, minutes: 48, seconds: 0)
        );
        var clipSizesByName = new Dictionary<string, long>
        {
            ["00021"] = 18874245120,
            ["00050"] = 2147483648,
        };

        // Act
        var mainPlaylist = BluRayMainPlaylistSelector.SelectMainPlaylist(
            [theatricalPlaylist, extendedPlaylist],
            clipSizesByName
        );

        // Assert
        mainPlaylist.ShouldBe(extendedPlaylist);
    }
}
