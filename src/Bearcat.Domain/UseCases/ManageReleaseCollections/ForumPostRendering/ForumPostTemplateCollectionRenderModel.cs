using Bearcat.Domain.Shared.ForumPostRendering;
using Bearcat.Domain.UseCases.ManageReleases.ForumPostRendering;

namespace Bearcat.Domain.UseCases.ManageReleaseCollections.ForumPostRendering;

public sealed record ForumPostTemplateCollectionRenderModel
{
    [ForumPostTemplateVariable("Release collection data.", IncludeChildren = true)]
    public required ForumPostTemplateCollectionModel Collection { get; init; }

    [ForumPostTemplateVariable(
        "Series metadata resolved from a metadata database.",
        IncludeChildren = true
    )]
    public required ForumPostTemplateSeriesModel Series { get; init; }

    [ForumPostTemplateVariable(
        "Loop over the releases in the collection.",
        LoopVariable = "release",
        ElementType = typeof(ForumPostTemplateCollectionReleaseModel)
    )]
    public required IReadOnlyList<ForumPostTemplateCollectionReleaseModel> Releases { get; init; }

    [ForumPostTemplateVariable(
        "Loop over the upload slots of the collection.",
        LoopVariable = "upload_slot",
        ElementType = typeof(ForumPostTemplateCollectionUploadSlotModel)
    )]
    public required IReadOnlyList<ForumPostTemplateCollectionUploadSlotModel> UploadSlots { get; init; }
}

public sealed record ForumPostTemplateCollectionModel
{
    [ForumPostTemplateVariable("Collection name.")]
    public required string Name { get; init; }

    [ForumPostTemplateVariable("Collection key.")]
    public required string Key { get; init; }

    [ForumPostTemplateVariable("Release group name.")]
    public required string ReleaseGroup { get; init; }

    [ForumPostTemplateVariable("Primary language name.")]
    public required string PrimaryLanguage { get; init; }

    [ForumPostTemplateVariable(
        "IMDb id of the series, e.g. tt0944947. Taken from the releases of the collection."
    )]
    public required string ImdbId { get; init; }

    [ForumPostTemplateVariable("IMDb title URL of the series.")]
    public required string ImdbUrl { get; init; }

    [ForumPostTemplateVariable(
        "TMDB id of the series without the tv prefix, e.g. 1399. Taken from the releases of the collection."
    )]
    public required string TmdbId { get; init; }

    [ForumPostTemplateVariable("TMDB TV show URL of the series.")]
    public required string TmdbUrl { get; init; }

    [ForumPostTemplateVariable(
        "TVDB series id, e.g. 121361. Taken from the releases of the collection."
    )]
    public required string TvdbId { get; init; }

    [ForumPostTemplateVariable("TVDB series URL.")]
    public required string TvdbUrl { get; init; }

    [ForumPostTemplateVariable(
        "Sum of release.main_video.size_bytes over all releases of the collection. Releases without a main video count as 0."
    )]
    public required long MainVideoTotalSizeBytes { get; init; }

    [ForumPostTemplateVariable(
        "Distinct two-letter language codes of the audio streams of the main videos of all releases of the collection, e.g. de. The primary language comes first. Streams without a language are skipped.",
        LoopVariable = "language_code"
    )]
    public required IReadOnlyList<string> AudioLanguageCodes { get; init; }

    [ForumPostTemplateVariable(
        "Names of the audio languages in the same order as audio_language_codes, written in the primary language of the collection (English when it is unknown), e.g. Deutsch or German.",
        LoopVariable = "language"
    )]
    public required IReadOnlyList<string> AudioLanguages { get; init; }

    [ForumPostTemplateVariable(
        "Distinct two-letter language codes of the subtitle streams of the main videos and of the external subtitle files (.idx, .srt, .ass, .ssa, .sup) in the release folders of all releases of the collection, e.g. de. The language of .srt, .ass, .ssa and .sup files is taken from a language code or name as last part of the file name, e.g. Movie.de.srt. The primary language comes first. Subtitles without a language are skipped.",
        LoopVariable = "language_code"
    )]
    public required IReadOnlyList<string> SubtitleLanguageCodes { get; init; }

    [ForumPostTemplateVariable(
        "Names of the subtitle languages in the same order as subtitle_language_codes, written in the primary language of the collection (English when it is unknown), e.g. Deutsch or German.",
        LoopVariable = "language"
    )]
    public required IReadOnlyList<string> SubtitleLanguages { get; init; }
}

public sealed record ForumPostTemplateCollectionUploadSlotModel
{
    [ForumPostTemplateVariable("Upload slot name.")]
    public required string Name { get; init; }

    [ForumPostTemplateVariable("Upload slot key.")]
    public required string Key { get; init; }

    [ForumPostTemplateVariable(
        "Loop over the link crypter containers of the upload slot. These are the collection containers that bundle the links of all releases of the slot. One entry per link crypter.",
        LoopVariable = "crypter",
        ElementType = typeof(ForumPostTemplateLinkCrypterModel)
    )]
    public required IReadOnlyList<ForumPostTemplateLinkCrypterModel> LinkCrypters { get; init; }
}

public sealed record ForumPostTemplateSeriesModel
{
    public static ForumPostTemplateSeriesModel Empty { get; } =
        new()
        {
            Title = string.Empty,
            Description = string.Empty,
            CoverUrl = string.Empty,
            DatabaseUrl = string.Empty,
        };

    [ForumPostTemplateVariable("Series title.")]
    public required string Title { get; init; }

    [ForumPostTemplateVariable("Series description (German when available).")]
    public required string Description { get; init; }

    [ForumPostTemplateVariable("Series cover image URL.")]
    public required string CoverUrl { get; init; }

    [ForumPostTemplateVariable("Series database URL, e.g. a thetvdb.com URL.")]
    public required string DatabaseUrl { get; init; }
}

public sealed record ForumPostTemplateCollectionReleaseModel
{
    [ForumPostTemplateVariable("Release name.")]
    public required string Name { get; init; }

    [ForumPostTemplateVariable(
        "Title of the movie, show or game. Taken from the media database metadata, then from the release info, then from the parsed release name. Titles equal to the release name are skipped."
    )]
    public required string Title { get; init; }

    [ForumPostTemplateVariable("Primary language name.")]
    public required string PrimaryLanguage { get; init; }

    [ForumPostTemplateVariable("Stored NFO content for the release.")]
    public required string Nfo { get; init; }

    [ForumPostTemplateVariable("Steam app id, e.g. 1172710.")]
    public required string SteamAppId { get; init; }

    [ForumPostTemplateVariable("Steam store page URL.")]
    public required string SteamUrl { get; init; }

    [ForumPostTemplateVariable("IMDb id, e.g. tt0133093.")]
    public required string ImdbId { get; init; }

    [ForumPostTemplateVariable("IMDb title URL.")]
    public required string ImdbUrl { get; init; }

    [ForumPostTemplateVariable("TMDB id without the movie/tv prefix, e.g. 12775.")]
    public required string TmdbId { get; init; }

    [ForumPostTemplateVariable("TMDB movie or TV show URL.")]
    public required string TmdbUrl { get; init; }

    [ForumPostTemplateVariable("Main video file (largest video file).", IncludeChildren = true)]
    public required ForumPostTemplateMediaFileModel MainVideo { get; init; }

    [ForumPostTemplateVariable(
        "Loop over all extracted media files.",
        LoopVariable = "file",
        ElementType = typeof(ForumPostTemplateMediaFileModel)
    )]
    public required IReadOnlyList<ForumPostTemplateMediaFileModel> MediaFiles { get; init; }

    [ForumPostTemplateVariable(
        "Distinct two-letter language codes of the audio streams of the main video, e.g. de. The primary language comes first. Streams without a language are skipped.",
        LoopVariable = "language_code"
    )]
    public required IReadOnlyList<string> AudioLanguageCodes { get; init; }

    [ForumPostTemplateVariable(
        "Names of the audio languages in the same order as audio_language_codes, written in the primary language of the release (English when it is unknown), e.g. Deutsch or German.",
        LoopVariable = "language"
    )]
    public required IReadOnlyList<string> AudioLanguages { get; init; }

    [ForumPostTemplateVariable(
        "Distinct two-letter language codes of the subtitle streams of the main video and of the external subtitle files (.idx, .srt, .ass, .ssa, .sup) in the release folder, e.g. de. The language of .srt, .ass, .ssa and .sup files is taken from a language code or name as last part of the file name, e.g. Movie.de.srt. The primary language comes first. Subtitles without a language are skipped.",
        LoopVariable = "language_code"
    )]
    public required IReadOnlyList<string> SubtitleLanguageCodes { get; init; }

    [ForumPostTemplateVariable(
        "Names of the subtitle languages in the same order as subtitle_language_codes, written in the primary language of the release (English when it is unknown), e.g. Deutsch or German.",
        LoopVariable = "language"
    )]
    public required IReadOnlyList<string> SubtitleLanguages { get; init; }

    [ForumPostTemplateVariable("First resolved release info.", IncludeChildren = true)]
    public required ForumPostTemplateReleaseInfoModel ReleaseInfo { get; init; }

    [ForumPostTemplateVariable("Parsed release classification.", IncludeChildren = true)]
    public required ForumPostTemplateClassificationModel Classification { get; init; }

    [ForumPostTemplateVariable(
        "Loop over upload configurations.",
        LoopVariable = "upload",
        ElementType = typeof(ForumPostTemplateUploadModel)
    )]
    public required IReadOnlyList<ForumPostTemplateUploadModel> Uploads { get; init; }

    [ForumPostTemplateVariable(
        "Loop over link crypter containers that contain all hosters of the release as mirrors (container scope \"Release (all hosters as mirrors)\"). One entry per link crypter, so a post can show a single download link.",
        LoopVariable = "crypter",
        ElementType = typeof(ForumPostTemplateLinkCrypterModel)
    )]
    public required IReadOnlyList<ForumPostTemplateLinkCrypterModel> LinkCrypters { get; init; }
}
