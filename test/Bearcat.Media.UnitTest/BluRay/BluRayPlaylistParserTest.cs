using System.Buffers.Binary;
using System.Text;
using Bearcat.Media.BluRay;
using Shouldly;

namespace Bearcat.Media.UnitTest.BluRay;

public class BluRayPlaylistParserTest
{
    private const int PresentationTicksPerSecond = 45000;
    private const int PlayListStartAddress = 40;

    [Test]
    public void Parse_MultiAngleAndPaddedPlayItems_ReturnsDistinctClipNamesInOrderAndSummedDuration()
    {
        // Arrange
        var multiAnglePlayItem = BuildPlayItem(
            clipName: "00001",
            inTime: 0,
            outTime: 60 * PresentationTicksPerSecond,
            additionalAngleClipNames: ["00002"],
            paddingByteCount: 0
        );
        var paddedPlayItem = BuildPlayItem(
            clipName: "00003",
            inTime: 90000,
            outTime: 90000 + 30 * PresentationTicksPerSecond,
            additionalAngleClipNames: [],
            paddingByteCount: 7
        );
        var repeatedClipPlayItem = BuildPlayItem(
            clipName: "00001",
            inTime: 45000,
            outTime: 45000 + 10 * PresentationTicksPerSecond,
            additionalAngleClipNames: [],
            paddingByteCount: 0
        );
        var content = BuildPlaylistContent([
            multiAnglePlayItem,
            paddedPlayItem,
            repeatedClipPlayItem,
        ]);

        // Act
        var playlist = BluRayPlaylistParser.Parse("00021.mpls", content);

        // Assert
        playlist.FileName.ShouldBe("00021.mpls");
        playlist.ClipNames.ShouldBe(["00001", "00002", "00003"]);
        playlist.Duration.ShouldBe(TimeSpan.FromSeconds(100));
    }

    private static byte[] BuildPlaylistContent(List<byte[]> playItems)
    {
        var content = new List<byte>();
        content.AddRange(Encoding.ASCII.GetBytes("MPLS0200"));
        AddUInt32(content, PlayListStartAddress);
        content.AddRange(new byte[PlayListStartAddress - content.Count]);

        var playItemBytes = playItems.SelectMany(playItem => playItem).ToList();
        AddUInt32(content, (uint)(6 + playItemBytes.Count));
        AddUInt16(content, 0);
        AddUInt16(content, (ushort)playItems.Count);
        AddUInt16(content, 0);
        content.AddRange(playItemBytes);

        return content.ToArray();
    }

    private static byte[] BuildPlayItem(
        string clipName,
        uint inTime,
        uint outTime,
        List<string> additionalAngleClipNames,
        int paddingByteCount
    )
    {
        var isMultiAngle = additionalAngleClipNames.Count > 0;
        var connectionCondition = 1;
        var playItemData = new List<byte>();
        playItemData.AddRange(Encoding.ASCII.GetBytes(clipName + "M2TS"));
        AddUInt16(playItemData, (ushort)((isMultiAngle ? 1 << 4 : 0) | connectionCondition));
        playItemData.Add(0);
        AddUInt32(playItemData, inTime);
        AddUInt32(playItemData, outTime);
        playItemData.AddRange(new byte[12]);

        if (isMultiAngle)
        {
            playItemData.Add((byte)(additionalAngleClipNames.Count + 1));
            playItemData.Add(0);

            foreach (var angleClipName in additionalAngleClipNames)
            {
                playItemData.AddRange(Encoding.ASCII.GetBytes(angleClipName + "M2TS"));
                playItemData.Add(0);
            }
        }

        playItemData.AddRange(Enumerable.Repeat((byte)0xFF, paddingByteCount));

        var playItem = new List<byte>();
        AddUInt16(playItem, (ushort)playItemData.Count);
        playItem.AddRange(playItemData);

        return playItem.ToArray();
    }

    private static void AddUInt16(List<byte> content, ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        content.AddRange(bytes);
    }

    private static void AddUInt32(List<byte> content, uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        content.AddRange(bytes);
    }
}
