using System.Globalization;
using Bearcat.Domain.Shared;
using Bearcat.Domain.UseCases.ManageReleases.ReadModels;

namespace Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;

public static class MediaStreamDisplayNames
{
    private const string UnknownLanguageName = "Unknown";

    private static readonly Dictionary<string, string> ContainerShortNames = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Matroska"] = "MKV",
        ["MPEG-4"] = "MP4",
        ["Blu-ray Playlist"] = "Blu-ray",
        ["ISO 9660 / DVD Video"] = "DVD",
    };

    private static readonly Dictionary<string, string> AudioCodecShortNames = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["AC-3"] = "AC3",
        ["E-AC-3"] = "E-AC3",
        ["AAC"] = "AAC",
        ["AAC LC"] = "AAC",
        ["MLP FBA"] = "TrueHD",
    };

    private static readonly Dictionary<int, string> ChannelsShortNames = new()
    {
        [1] = "1.0",
        [2] = "2.0",
        [6] = "5.1",
        [8] = "7.1",
    };

    private static readonly Dictionary<string, string> SubtitleFormatShortNames = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["S_TEXT/UTF8"] = "SRT",
        ["S_HDMV/PGS"] = "PGS",
        ["S_VOBSUB"] = "VobSub",
        ["S_TEXT/ASS"] = "ASS",
        ["S_TEXT/SSA"] = "ASS",
        ["S_TEXT/WEBVTT"] = "WebVTT",
    };

    public static string GetContainerShortName(string? container)
    {
        if (string.IsNullOrWhiteSpace(container))
        {
            return string.Empty;
        }

        return ContainerShortNames.GetValueOrDefault(container, container);
    }

    public static string GetAudioCodecShortName(string codec, string? profile)
    {
        var shortName = AudioCodecShortNames.GetValueOrDefault(codec, codec);

        if (
            string.Equals(codec, "DTS", StringComparison.OrdinalIgnoreCase)
            && ContainsIgnoringCase(profile, "Master Audio")
        )
        {
            shortName = "DTS-HD MA";
        }

        return ContainsIgnoringCase(profile, "Atmos") ? $"{shortName} Atmos" : shortName;
    }

    public static string GetChannelsShortName(int? channels)
    {
        if (channels is null)
        {
            return string.Empty;
        }

        return ChannelsShortNames.GetValueOrDefault(channels.Value, $"{channels.Value}ch");
    }

    public static string GetSubtitleFormatShortName(string? codecId, string codec)
    {
        return codecId is null ? codec : SubtitleFormatShortNames.GetValueOrDefault(codecId, codec);
    }

    public static string GetLanguageEnglishName(string? languageCode)
    {
        if (
            string.IsNullOrWhiteSpace(languageCode)
            || string.Equals(languageCode, "und", StringComparison.OrdinalIgnoreCase)
        )
        {
            return UnknownLanguageName;
        }

        return LanguageCatalog.Resolve(languageCode) ?? languageCode;
    }

    public static string FormatBitrateMbps(int? bitrateKbps)
    {
        if (bitrateKbps is null)
        {
            return string.Empty;
        }

        var bitrateMbps = Math.Round(bitrateKbps.Value / 1000m, 1, MidpointRounding.AwayFromZero);

        return bitrateMbps.ToString("0.0", CultureInfo.InvariantCulture);
    }

    public static string BuildSubtitleSummary(
        IReadOnlyList<ReleaseSubtitleStreamReadModel> subtitleStreams
    )
    {
        if (subtitleStreams.Count == 0)
        {
            return string.Empty;
        }

        var hasForcedStream = subtitleStreams.Any(IsForced);

        var languageEntries = subtitleStreams
            .GroupBy(stream => GetLanguageEnglishName(stream.Language))
            .Select(group =>
                hasForcedStream
                    ? BuildForcedAwareLanguageEntry(group.Key, group.ToList())
                    : AppendCount(group.Key, group.Count())
            )
            .ToList();

        var formats = subtitleStreams
            .Select(stream => GetSubtitleFormatShortName(stream.CodecId, stream.Codec))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return $"{string.Join(", ", languageEntries)} ({string.Join("/", formats)})";
    }

    private static string BuildForcedAwareLanguageEntry(
        string languageName,
        IReadOnlyList<ReleaseSubtitleStreamReadModel> streams
    )
    {
        var parts = new List<string>();
        var fullStreamCount = streams.Count(stream => !IsForced(stream));

        if (streams.Any(IsForced))
        {
            parts.Add("Forced");
        }

        if (fullStreamCount > 0)
        {
            parts.Add(AppendCount("Full", fullStreamCount));
        }

        return $"{languageName} {string.Join(" / ", parts)}";
    }

    private static string AppendCount(string value, int count)
    {
        return count > 1 ? $"{value} ({count}x)" : value;
    }

    private static bool IsForced(ReleaseSubtitleStreamReadModel stream)
    {
        return stream.Forced || ContainsIgnoringCase(stream.Title, "forced");
    }

    private static bool ContainsIgnoringCase(string? value, string part)
    {
        return value?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;
    }
}
