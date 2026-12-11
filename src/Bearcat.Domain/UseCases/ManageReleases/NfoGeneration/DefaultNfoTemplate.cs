namespace Bearcat.Domain.UseCases.ManageReleases.NfoGeneration;

public static class DefaultNfoTemplate
{
    public const string Body = """
        {{ text.pad_right "Title" 17 "." }}: {{ release.title }}
        {{ if release.imdb_url != "" ~}}
        {{ text.pad_right "IMDb" 17 "." }}: {{ release.imdb_url }}
        {{ else if release.tmdb_url != "" ~}}
        {{ text.pad_right "TMDB" 17 "." }}: {{ release.tmdb_url }}
        {{ end ~}}

        {{ text.pad_right "Format" 17 "." }}: {{ release.main_video.video.codec }} @ {{ release.main_video.container_short }}
        {{ text.pad_right "Video" 17 "." }}: {{ release.main_video.video.resolution }}{{ if release.main_video.video.rate_control != "" }} ({{ release.main_video.video.rate_control }}){{ end }}{{ if release.main_video.video.bitrate_mbps != "" }} @ {{ release.main_video.video.bitrate_mbps }} Mb/s{{ end }}
        {{ if release.main_video.video.is_hdr ~}}
        {{ text.pad_right "HDR" 17 "." }}: {{ release.main_video.video.hdr_formats | array.join ", " }}
        {{ end ~}}
        {{ for audio in release.main_video.audio_streams ~}}
        {{ if for.first; audio_label = "Audio"; else; audio_label = "Audio" + (for.index + 1); end ~}}
        {{ text.pad_right audio_label 17 "." }}: {{ audio.language_name }} {{ audio.codec_short }}{{ if audio.channels_short != "" }} {{ audio.channels_short }}{{ end }}{{ if audio.bitrate_kbps != null }} @ {{ audio.bitrate_kbps }} kb/s{{ end }}
        {{ end ~}}
        {{ text.pad_right "Subtitles" 17 "." }}: {{ if release.main_video.subtitle_summary != "" }}{{ release.main_video.subtitle_summary }}{{ else }}None{{ end }}
        {{ text.pad_right "Runtime" 17 "." }}: {{ release.main_video.duration }}
        """;
}
