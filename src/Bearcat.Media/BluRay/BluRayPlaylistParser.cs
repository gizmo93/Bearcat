using System.Buffers.Binary;
using System.Text;

namespace Bearcat.Media.BluRay;

public static class BluRayPlaylistParser
{
    private const int PlayListStartAddressOffset = 8;
    private const int ClipNameLength = 5;
    private const int AngleEntryLength = 10;
    private const double PresentationTicksPerSecond = 45000;

    public static BluRayPlaylist Parse(string fileName, byte[] content)
    {
        var playListStart = (int)ReadUInt32(content, PlayListStartAddressOffset);
        var playItemCount = ReadUInt16(content, playListStart + 6);
        var playItemStart = playListStart + 10;
        var clipNames = new List<string>();
        long durationTicks = 0;

        for (var playItemIndex = 0; playItemIndex < playItemCount; playItemIndex++)
        {
            var playItemLength = ReadUInt16(content, playItemStart);
            var playItemDataStart = playItemStart + 2;

            clipNames.Add(ReadClipName(content, playItemDataStart));

            var isMultiAngle = ((ReadUInt16(content, playItemDataStart + 9) >> 4) & 1) == 1;
            var inTime = ReadUInt32(content, playItemDataStart + 12);
            var outTime = ReadUInt32(content, playItemDataStart + 16);
            durationTicks += (long)outTime - inTime;

            if (isMultiAngle)
            {
                var angleCount = content[playItemDataStart + 32];
                var angleEntryStart = playItemDataStart + 34;

                for (var angleIndex = 1; angleIndex < angleCount; angleIndex++)
                {
                    clipNames.Add(ReadClipName(content, angleEntryStart));
                    angleEntryStart += AngleEntryLength;
                }
            }

            playItemStart = playItemDataStart + playItemLength;
        }

        return new BluRayPlaylist(
            FileName: fileName,
            ClipNames: clipNames.Distinct().ToList(),
            Duration: TimeSpan.FromSeconds(durationTicks / PresentationTicksPerSecond)
        );
    }

    private static string ReadClipName(byte[] content, int offset)
    {
        return Encoding.ASCII.GetString(content, offset, ClipNameLength);
    }

    private static ushort ReadUInt16(byte[] content, int offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(content.AsSpan(offset));
    }

    private static uint ReadUInt32(byte[] content, int offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(offset));
    }
}
