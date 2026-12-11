using System.Globalization;
using System.Text.Json;

namespace Bearcat.Abstractions.Media;

public static class MediaInfoOutputParser
{
    private const string BluRayDolbyVisionEnhancementLayerId = "4117";

    public static MediaFileMetadata? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (
                !document.RootElement.TryGetProperty("media", out var media)
                || media.ValueKind != JsonValueKind.Object
                || !media.TryGetProperty("track", out var tracks)
                || tracks.ValueKind != JsonValueKind.Array
            )
            {
                return null;
            }

            string? containerFormat = null;
            long? sizeBytes = null;
            TimeSpan? duration = null;
            var videoTracks = new List<JsonElement>();
            var audioStreams = new List<MediaAudioStreamMetadata>();
            var subtitleStreams = new List<MediaSubtitleStreamMetadata>();

            foreach (var track in tracks.EnumerateArray())
            {
                switch (GetString(track, "@type"))
                {
                    case "General":
                        containerFormat = GetString(track, "Format");
                        sizeBytes = ParseLong(GetString(track, "FileSize"));
                        duration = ParseDuration(GetString(track, "Duration"));
                        break;
                    case "Video":
                        videoTracks.Add(track);
                        break;
                    case "Audio":
                        audioStreams.Add(ParseAudioStream(track));
                        break;
                    case "Text":
                        subtitleStreams.Add(ParseSubtitleStream(track));
                        break;
                }
            }

            return new MediaFileMetadata(
                ContainerFormat: containerFormat,
                SizeBytes: sizeBytes,
                Duration: duration,
                VideoStream: videoTracks.Count == 0
                    ? null
                    : ParseVideoStream(
                        track: videoTracks.First(),
                        hasDolbyVisionEnhancementLayer: videoTracks
                            .Skip(1)
                            .Any(IsBluRayDolbyVisionEnhancementLayer)
                    ),
                AudioStreams: audioStreams,
                SubtitleStreams: subtitleStreams
            );
        }
    }

    private static MediaVideoStreamMetadata ParseVideoStream(
        JsonElement track,
        bool hasDolbyVisionEnhancementLayer
    )
    {
        return new MediaVideoStreamMetadata(
            Index: ParseInt(GetString(track, "StreamOrder")) ?? 0,
            Codec: GetString(track, "Format") ?? "unknown",
            CodecProfile: GetString(track, "Format_Profile"),
            IsDefault: ParseYesNo(GetString(track, "Default")),
            Language: GetString(track, "Language"),
            Title: GetString(track, "Title"),
            Width: ParseInt(GetString(track, "Width")),
            Height: ParseInt(GetString(track, "Height")),
            Fps: ParseDouble(GetString(track, "FrameRate")),
            PixelFormat: ComposePixelFormat(track),
            BitrateKbps: ParseBitrateKbps(track),
            RateControl: ParseRateControl(track),
            TransferCharacteristics: GetString(track, "transfer_characteristics"),
            HdrFormats: GetHdrFormats(track, hasDolbyVisionEnhancementLayer)
        );
    }

    private static bool IsBluRayDolbyVisionEnhancementLayer(JsonElement track)
    {
        return GetString(track, "Format") == "HEVC"
            && GetString(track, "ID") == BluRayDolbyVisionEnhancementLayerId;
    }

    private static List<string> GetHdrFormats(
        JsonElement track,
        bool hasDolbyVisionEnhancementLayer
    )
    {
        var hdrFormat = GetString(track, "HDR_Format") ?? string.Empty;
        var compatibleFormats = (GetString(track, "HDR_Format_Compatibility") ?? string.Empty)
            .Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        var transferCharacteristics = GetString(track, "transfer_characteristics");
        var hdrFormats = new List<string>();

        if (
            hasDolbyVisionEnhancementLayer
            || hdrFormat.Contains("Dolby Vision", StringComparison.Ordinal)
        )
        {
            hdrFormats.Add(VideoHdrFormatNames.DolbyVision);
        }

        if (
            hdrFormat.Contains("SMPTE ST 2094 App 4", StringComparison.Ordinal)
            || compatibleFormats.Any(format =>
                format.StartsWith(VideoHdrFormatNames.Hdr10Plus, StringComparison.Ordinal)
            )
        )
        {
            hdrFormats.Add(VideoHdrFormatNames.Hdr10Plus);
        }

        if (
            hdrFormat.Contains("SMPTE ST 2086", StringComparison.Ordinal)
            || compatibleFormats.Contains(VideoHdrFormatNames.Hdr10)
        )
        {
            hdrFormats.Add(VideoHdrFormatNames.Hdr10);
        }

        if (transferCharacteristics == "HLG")
        {
            hdrFormats.Add(VideoHdrFormatNames.HybridLogGamma);
        }

        if (hdrFormats.Count == 0 && transferCharacteristics == "PQ")
        {
            hdrFormats.Add(VideoHdrFormatNames.Hdr10);
        }

        return hdrFormats;
    }

    private static MediaAudioStreamMetadata ParseAudioStream(JsonElement track)
    {
        return new MediaAudioStreamMetadata(
            Index: ParseInt(GetString(track, "StreamOrder")) ?? 0,
            Codec: GetString(track, "Format") ?? "unknown",
            CodecProfile: GetString(track, "Format_Commercial_IfAny")
                ?? GetString(track, "Format_AdditionalFeatures"),
            IsDefault: ParseYesNo(GetString(track, "Default")),
            Language: GetString(track, "Language"),
            Title: GetString(track, "Title"),
            SampleRate: ParseInt(GetString(track, "SamplingRate")),
            ChannelLayout: GetString(track, "ChannelLayout"),
            Channels: ParseInt(GetString(track, "Channels")),
            BitrateKbps: ParseBitrateKbps(track)
        );
    }

    private static MediaSubtitleStreamMetadata ParseSubtitleStream(JsonElement track)
    {
        return new MediaSubtitleStreamMetadata(
            Index: ParseInt(GetString(track, "StreamOrder")) ?? 0,
            Codec: GetString(track, "Format") ?? "unknown",
            CodecId: GetString(track, "CodecID"),
            IsDefault: ParseYesNo(GetString(track, "Default")),
            Forced: ParseYesNo(GetString(track, "Forced")),
            Language: GetString(track, "Language"),
            Title: GetString(track, "Title")
        );
    }

    private static string? ComposePixelFormat(JsonElement track)
    {
        var parts = new List<string>();

        var colorSpace = GetString(track, "ColorSpace");
        if (!string.IsNullOrWhiteSpace(colorSpace))
        {
            parts.Add(colorSpace);
        }

        var chromaSubsampling = GetString(track, "ChromaSubsampling");
        if (!string.IsNullOrWhiteSpace(chromaSubsampling))
        {
            parts.Add(chromaSubsampling);
        }

        var bitDepth = GetString(track, "BitDepth");
        if (!string.IsNullOrWhiteSpace(bitDepth))
        {
            parts.Add($"{bitDepth} bit");
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static int? ParseBitrateKbps(JsonElement track)
    {
        var bitrate = ParseLong(GetString(track, "BitRate"))
            ?? ParseLong(GetString(track, "BitRate_Nominal"));

        if (bitrate is > 0)
        {
            return (int)(bitrate.Value / 1000);
        }

        var streamSizeBytes = ParseLong(GetString(track, "StreamSize"));
        var durationSeconds = ParseDouble(GetString(track, "Duration"));

        if (streamSizeBytes is not > 0 || durationSeconds is not > 0)
        {
            return null;
        }

        return (int)Math.Round(streamSizeBytes.Value * 8 / durationSeconds.Value / 1000);
    }

    private static string? ParseRateControl(JsonElement track)
    {
        var rateControl = GetString(track, "Encoded_Library_Settings")
            ?.Split(" / ", StringSplitOptions.TrimEntries)
            .FirstOrDefault(setting => setting.StartsWith("rc=", StringComparison.Ordinal))
            ?["rc=".Length..];

        if (string.IsNullOrWhiteSpace(rateControl))
        {
            return GetString(track, "BitRate_Mode");
        }

        return rateControl == "2pass" ? rateControl : rateControl.ToUpperInvariant();
    }

    private static TimeSpan? ParseDuration(string? value)
    {
        var seconds = ParseDouble(value);
        return seconds is > 0 ? TimeSpan.FromSeconds(seconds.Value) : null;
    }

    private static bool ParseYesNo(string? value)
    {
        return string.Equals(value, "Yes", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetString(JsonElement element, string name)
    {
        return
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? Normalize(value.GetString())
            : null;
    }

    private static int? ParseInt(string? value)
    {
        return int.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : null;
    }

    private static long? ParseLong(string? value)
    {
        return long.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : null;
    }

    private static double? ParseDouble(string? value)
    {
        return double.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : null;
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
