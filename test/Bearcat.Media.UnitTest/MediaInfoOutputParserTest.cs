using System.Text.Json;
using Bearcat.Abstractions.Media;
using Shouldly;

namespace Bearcat.Media.UnitTest;

public class MediaInfoOutputParserTest
{
    private const string MultiTrackJson = """
        {
            "media": {
                "@ref": "/releases/movie.mkv",
                "track": [
                    {
                        "@type": "General",
                        "VideoCount": "1",
                        "AudioCount": "2",
                        "Format": "Matroska",
                        "FileSize": "11811160064",
                        "Duration": "5918.500"
                    },
                    {
                        "@type": "Video",
                        "StreamOrder": "0",
                        "ID": "1",
                        "Format": "HEVC",
                        "Format_Profile": "Main 10",
                        "Format_Level": "5.1",
                        "Width": "3840",
                        "Height": "1600",
                        "FrameRate": "23.976",
                        "ColorSpace": "YUV",
                        "ChromaSubsampling": "4:2:0",
                        "BitDepth": "10",
                        "transfer_characteristics": "PQ",
                        "HDR_Format": "SMPTE ST 2086",
                        "Default": "Yes",
                        "Forced": "No"
                    },
                    {
                        "@type": "Audio",
                        "@typeorder": "1",
                        "StreamOrder": "1",
                        "Format": "E-AC-3",
                        "Format_Commercial_IfAny": "Dolby Digital Plus",
                        "Channels": "6",
                        "ChannelLayout": "L R C LFE Ls Rs",
                        "SamplingRate": "48000",
                        "BitRate": "640000",
                        "Title": "German",
                        "Language": "de",
                        "Default": "Yes",
                        "Forced": "No"
                    },
                    {
                        "@type": "Audio",
                        "@typeorder": "2",
                        "StreamOrder": "2",
                        "Format": "E-AC-3",
                        "Channels": "6",
                        "ChannelLayout": "L R C LFE Ls Rs",
                        "SamplingRate": "48000",
                        "Language": "en",
                        "Default": "No",
                        "Forced": "No"
                    },
                    {
                        "@type": "Text",
                        "StreamOrder": "3",
                        "Format": "UTF-8",
                        "Language": "de",
                        "Default": "No",
                        "Forced": "Yes"
                    },
                    {
                        "@type": "Image",
                        "Format": "JPEG",
                        "Title": "cover"
                    }
                ]
            }
        }
        """;

    [Test]
    public void Parse_ReadsVideoStreamAndIgnoresImageTrack()
    {
        // Act
        var metadata = MediaInfoOutputParser.Parse(MultiTrackJson);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.Codec.ShouldBe("HEVC");
        metadata.VideoStream.CodecProfile.ShouldBe("Main 10");
        metadata.VideoStream.Width.ShouldBe(3840);
        metadata.VideoStream.Height.ShouldBe(1600);
        metadata.VideoStream.Fps.ShouldBe(23.976);
        metadata.VideoStream.PixelFormat.ShouldBe("YUV 4:2:0 10 bit");
        metadata.VideoStream.IsDefault.ShouldBeTrue();
    }

    [TestCase("SMPTE ST 2086", "HDR10", "PQ", "HDR10")]
    [TestCase("Dolby Vision", null, null, "Dolby Vision")]
    [TestCase("Dolby Vision", null, "PQ", "Dolby Vision")]
    [TestCase("Dolby Vision / SMPTE ST 2086", "Blu-ray / HDR10", "PQ", "Dolby Vision, HDR10")]
    [TestCase("Dolby Vision / SMPTE ST 2086", "HDR10 / HDR10", "PQ", "Dolby Vision, HDR10")]
    [TestCase(
        "Dolby Vision / SMPTE ST 2094 App 4",
        "Blu-ray / HDR10+ Profile B",
        "PQ",
        "Dolby Vision, HDR10+"
    )]
    [TestCase("SMPTE ST 2094 App 4", null, "PQ", "HDR10+")]
    [TestCase(null, null, "PQ", "HDR10")]
    [TestCase(null, null, "HLG", "HLG")]
    [TestCase(null, null, "BT.709", "")]
    public void Parse_HdrFieldsOfVideoTrack_ReturnsHdrFormats(
        string? hdrFormat,
        string? hdrFormatCompatibility,
        string? transferCharacteristics,
        string expectedHdrFormats
    )
    {
        // Arrange
        var videoTrack = new Dictionary<string, string?>
        {
            ["@type"] = "Video",
            ["ID"] = "1",
            ["Format"] = "HEVC",
            ["HDR_Format"] = hdrFormat,
            ["HDR_Format_Compatibility"] = hdrFormatCompatibility,
            ["transfer_characteristics"] = transferCharacteristics,
        };
        var json = BuildJson(videoTrack);

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        string.Join(", ", metadata.VideoStream.HdrFormats).ShouldBe(expectedHdrFormats);
    }

    [Test]
    public void Parse_BluRayPlaylistWithDolbyVisionEnhancementLayer_ReturnsDolbyVisionForMainVideo()
    {
        // Arrange
        var baseLayer = new Dictionary<string, string?>
        {
            ["@type"] = "Video",
            ["ID"] = "4113",
            ["Format"] = "HEVC",
            ["Width"] = "3840",
            ["HDR_Format"] = "SMPTE ST 2086",
            ["HDR_Format_Compatibility"] = "HDR10",
            ["transfer_characteristics"] = "PQ",
        };
        var enhancementLayer = new Dictionary<string, string?>
        {
            ["@type"] = "Video",
            ["ID"] = "4117",
            ["Format"] = "HEVC",
            ["Width"] = "1920",
            ["HDR_Format"] = "SMPTE ST 2086",
            ["HDR_Format_Compatibility"] = "HDR10",
            ["transfer_characteristics"] = "PQ",
        };
        var json = BuildJson(baseLayer, enhancementLayer);

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.Width.ShouldBe(3840);
        metadata.VideoStream.HdrFormats.ShouldBe(["Dolby Vision", "HDR10"]);
    }

    [Test]
    public void Parse_KeepsAllAudioStreams()
    {
        // Act
        var metadata = MediaInfoOutputParser.Parse(MultiTrackJson);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.AudioStreams.Count.ShouldBe(2);

        var german = metadata.AudioStreams[0];
        german.Codec.ShouldBe("E-AC-3");
        german.CodecProfile.ShouldBe("Dolby Digital Plus");
        german.Language.ShouldBe("de");
        german.ChannelLayout.ShouldBe("L R C LFE Ls Rs");
        german.Channels.ShouldBe(6);
        german.SampleRate.ShouldBe(48000);
        german.BitrateKbps.ShouldBe(640);
        german.IsDefault.ShouldBeTrue();

        var english = metadata.AudioStreams[1];
        english.Language.ShouldBe("en");
        english.BitrateKbps.ShouldBeNull();
        english.IsDefault.ShouldBeFalse();
    }

    [Test]
    public void Parse_ReadsSubtitleStreams()
    {
        // Act
        var metadata = MediaInfoOutputParser.Parse(MultiTrackJson);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.SubtitleStreams.Count.ShouldBe(1);
        metadata.SubtitleStreams[0].Codec.ShouldBe("UTF-8");
        metadata.SubtitleStreams[0].Language.ShouldBe("de");
        metadata.SubtitleStreams[0].Forced.ShouldBeTrue();
        metadata.SubtitleStreams[0].IsDefault.ShouldBeFalse();
    }

    [Test]
    public void Parse_ReadsContainerSizeAndDuration()
    {
        // Act
        var metadata = MediaInfoOutputParser.Parse(MultiTrackJson);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.ContainerFormat.ShouldBe("Matroska");
        metadata.SizeBytes.ShouldBe(11811160064);
        metadata.Duration.ShouldBe(TimeSpan.FromSeconds(5918.5));
    }

    [Test]
    public void Parse_X264TwoPassEncode_ReadsRateControlFromEncoderSettings()
    {
        // Arrange
        const string json = """
            {
                "media": {
                    "track": [
                        { "@type": "General", "Format": "Matroska", "Duration": "6275.102" },
                        {
                            "@type": "Video",
                            "Format": "AVC",
                            "Width": "1920",
                            "Height": "1040",
                            "BitRate": "16450000",
                            "Duration": "6275.102000000",
                            "Encoded_Library_Settings": "cabac=1 / ref=4 / me=umh / rc_lookahead=60 / rc=2pass / mbtree=1 / bitrate=16450 / ratetol=1.0"
                        },
                        {
                            "@type": "Text",
                            "Format": "UTF-8",
                            "CodecID": "S_TEXT/UTF8",
                            "Title": "German Forced",
                            "Language": "de",
                            "Forced": "No"
                        }
                    ]
                }
            }
            """;

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.RateControl.ShouldBe("2pass");
        metadata.VideoStream.BitrateKbps.ShouldBe(16450);
        metadata.SubtitleStreams[0].CodecId.ShouldBe("S_TEXT/UTF8");
    }

    [Test]
    public void Parse_X265ConstantBitrateEncode_ReadsUppercasedRateControl()
    {
        // Arrange
        const string json = """
            {
                "media": {
                    "track": [
                        { "@type": "General", "Format": "Matroska" },
                        {
                            "@type": "Video",
                            "Format": "HEVC",
                            "BitRate": "8056000",
                            "Encoded_Library_Settings": "cpuid=1111039 / frame-threads=4 / cbqpoffs=0 / crqpoffs=0 / rc=cbr / bitrate=8100 / qcomp=0.50"
                        }
                    ]
                }
            }
            """;

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.RateControl.ShouldBe("CBR");
    }

    [Test]
    public void Parse_NoEncoderSettings_UsesBitRateModeAsRateControl()
    {
        // Arrange
        const string json = """
            {
                "media": {
                    "track": [
                        { "@type": "General", "Format": "Matroska" },
                        {
                            "@type": "Video",
                            "Format": "AVC",
                            "BitRate_Mode": "CBR",
                            "BitRate": "9219000",
                            "BitRate_Nominal": "10000000"
                        }
                    ]
                }
            }
            """;

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.RateControl.ShouldBe("CBR");
        metadata.VideoStream.BitrateKbps.ShouldBe(9219);
    }

    [Test]
    public void Parse_FfmpegMuxedStreamWithoutBitrate_CalculatesBitrateFromStreamSizeAndDuration()
    {
        // Arrange
        const string json = """
            {
                "media": {
                    "track": [
                        { "@type": "General", "Format": "Matroska", "Encoded_Application": "Lavf58.76.100" },
                        {
                            "@type": "Video",
                            "Format": "AVC",
                            "Duration": "5271.183000000",
                            "StreamSize": "6818390016",
                            "Encoded_Library": "AVC Coding"
                        }
                    ]
                }
            }
            """;

        // Act
        var metadata = MediaInfoOutputParser.Parse(json);

        // Assert
        metadata.ShouldNotBeNull();
        metadata.VideoStream.ShouldNotBeNull();
        metadata.VideoStream.RateControl.ShouldBeNull();
        metadata.VideoStream.BitrateKbps.ShouldBe(10348);
    }

    [Test]
    public void Parse_InvalidJson_ReturnsNull()
    {
        // Act / Assert
        MediaInfoOutputParser.Parse("not json").ShouldBeNull();
        MediaInfoOutputParser.Parse("").ShouldBeNull();
        MediaInfoOutputParser.Parse("{}").ShouldBeNull();
    }

    [Test]
    public void Parse_MediaNull_ReturnsNull()
    {
        // Arrange
        const string json = """
            {
                "creatingLibrary": { "name": "MediaInfoLib", "version": "26.05" },
                "media": null
            }
            """;

        // Act / Assert
        MediaInfoOutputParser.Parse(json).ShouldBeNull();
    }

    private static string BuildJson(params Dictionary<string, string?>[] videoTracks)
    {
        var tracks = new List<Dictionary<string, string?>>
        {
            new() { ["@type"] = "General", ["Format"] = "Blu-ray Playlist" },
        }
            .Concat(videoTracks)
            .ToList();

        return JsonSerializer.Serialize(new { media = new { track = tracks } });
    }
}
