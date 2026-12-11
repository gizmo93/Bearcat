---
title: "Release Information and Metadata"
description: "Set up metadata sources, choose languages, and edit release information."
---

Bearcat stores three kinds of information for a release:

- **Release information** comes from scene databases: release name, size, video and audio type,
  database links, and other release details.
- **Metadata** describes the movie, TV show, or game: title, genre, description, cover image, and provider link.
- **Media data** is read from the local video files with MediaInfo. It contains codecs,
  resolution, duration, audio tracks, and subtitle tracks. Bearcat also detects external subtitle files
  (`.idx`, `.srt`, `.ass`, `.ssa`, `.sup`) in the release folder.
  Bearcat also reads DVD and Blu-ray images (`.iso`). For Blu-ray images, it reads the main playlist
  with 7-Zip without mounting the image.
  This needs 7-Zip 23.01 or newer; p7zip 17 and older cannot read Blu-ray images.

For example, Bearcat combines scene information from xREL with the title, description, and
higher-resolution cover from TMDB.

## Configure the sources

Open **Registrations > NFO database registrations** in the sidebar to enable sources for scene release
information and NFO files:

- **xREL** has good coverage for German scene releases.
- **SRRDB** also covers many English and international scene releases and can provide NFO files
  and IMDb IDs.
- **PreDB** has similar coverage to SRRDB, but stricter API limits. When both are enabled,
  Bearcat tries SRRDB first for NFO files.

![nfo-database-setup.png](images/nfo-database-setup.png)

xREL, SRRDB, and PreDB do not require account credentials.

Open **Registrations > Metadata sources** to register providers for movie, TV, and game metadata:

| Provider | Metadata | Credentials |
| --- | --- | --- |
| **The Movie Database (TMDB)** | Movies, TV series, and episodes | API key |
| **TheTVDB** | TV series | API key |
| **Steam** | Games | None |

![mediametadata-sources.png](images/mediametadata-sources.png)

After saving, use **Try login** to check the connection.

Bearcat checks active providers in a fixed order and uses the first match. It prefers the metadata
provider's cover and uses scene database values for missing details.

## Primary language

Set a primary language on a release or collection to request translated titles and descriptions
from metadata providers.

Choose the language when creating or editing a release or collection. A folder automation can set it
for all new releases, for example German for the pattern `*.GERMAN.*`.

![folder-automation-language.png](images/folder-automation-language.png)

Bearcat does not infer a language from release names. If none is set, the metadata provider uses
its default language.

The folder automation list shows each automation's language. On **Releases**, filter by language
or choose **Not set** to find releases without one. You can also select several releases to set
or clear their language together.

![releases-page-search-and-change-language.png](images/releases-page-search-and-change-language.png)

## How resolution works

1. Read the NFO from the release folder or fetch one from an active NFO database.
2. Fetch scene information from active NFO databases.
3. Extract IMDb IDs from the NFO and the xREL or SRRDB results.
4. Look up metadata using an IMDb ID and the primary language (if set). Without a matching ID, Bearcat searches using the title and other details from the release name.

For collections, Bearcat looks up a TV series using a manual TMDB or TVDB ID, or an IMDb ID from the
included releases. Without a matching ID, it searches by the collection name.

The **Release info resolution** background task handles missing data automatically. You can also
run these actions manually from the **Release Info** tab.

## The Release Info tab

![release-info-tab-and-settings.png](images/release-info-tab-and-settings.png)

The tab shows metadata and scene information separately. Available actions:

- **Refresh** reloads the current data from Bearcat's database.
- **Edit release info** opens the manual editor.
- **Resolve** contains:
  - **Resolve now**: looks up scene information and an official NFO (shown when no scene release information exists
    or the NFO is generated).
  - **Resolve metadata**: queries the active metadata sources again.
  - **Correct metadata match**: opens the dialog to fix a wrong match.
- **NFO** shows different actions depending on whether an NFO is stored:
  - Without a stored NFO: **Add NFO** and **Generate NFO**.
  - With a stored NFO: **Edit NFO**, **Save NFO file** (only available for releases with a release folder that has
    no `.nfo` file yet), and for generated NFOs also **Regenerate NFO** and **Delete generated NFO**.

Use the `...` menu to download the cover, extract media data, or delete the resolved release
information and metadata.

When an NFO is stored, Bearcat displays its text directly in the tab along with a copy button. Generated NFOs are
labeled **Generated**.

Each external IMDb ID appears once, with all sources that found it.

## Generate an NFO

For releases without an official NFO, such as P2P releases, **Generate NFO** creates a short NFO from the media
data of the main video. Extract the media data first. Until media data is available, this option stays disabled.

The layout comes from an [NFO template](/forum-post-templates/#nfo-templates). If you have not created any custom
NFO templates, Bearcat uses the built-in default layout. If you have multiple templates, pick the one you want
directly in the **NFO** menu.

![generate-nfo-menu.png](images/generate-nfo-menu.png)

- A generated NFO is labeled **Generated** and counts as an existing NFO for the **Required release infos**
  [quality check](/quality-gates/).
- Bearcat does not write it to the release folder automatically. If you need it as a file (for example, for a
  `*.nfo` file pattern check), use **NFO > Save NFO file**.
- The background task does not search again just because an NFO is generated. Click **Resolve > Resolve now** to
  look for an official NFO manually. If any lookup finds an official NFO, it replaces the generated one
  automatically.
- Use **NFO > Regenerate NFO** to render it again, for example after updating the template.
- Use **NFO > Delete generated NFO** to remove it. If you previously saved it as a file in the release folder,
  that file stays and will be read as an official NFO during the next resolution.
- Once you edit a generated NFO, Bearcat treats it as a manual NFO.

![generated-nfo.png](images/generated-nfo.png)

## Correct a wrong match

If Bearcat found the wrong movie, series, or game, select **Resolve > Correct metadata match** and enter the
right ID or link. Bearcat shows a preview. Click **Apply** to replace the metadata.

![correct-metadata-match-dialog.png](images/correct-metadata-match-dialog.png)

| For | Open from | Accepted input |
| --- | --- | --- |
| Release | **Release Info** tab | IMDb ID or URL, TMDB URL, Steam or SteamDB URL |
| Collection | `...` menu on the collection page | IMDb ID or URL, TMDB series URL, TVDB series URL |

The link must match the content type. For TMDB, use a movie link for movies and a series link for
episodes or collections. For games, use a Steam or SteamDB link.

Bearcat saves the ID from your input and the provider's IMDb ID as manual IDs. Manual IDs take
priority over IDs from the NFO, xREL, SRRDB, or metadata providers.

For a collection, Bearcat saves the corrected IDs for every included release, replacing their previous
manual IMDb, TMDB, and TVDB IDs. The collection must contain at least one release.

To undo a correction, open the dialog again and select **Remove correction**. Bearcat deletes the
manual IDs and looks up the metadata again. For a collection, it removes the manual IMDb, TMDB, and
TVDB IDs from every included release.

## Manual fallback

If no provider finds a match, use **Edit release info** to enter the values manually. You can also
enter an IMDb ID or URL. Bearcat stores this ID separately from those found in the NFO, xREL, or SRRDB.

Use **Add NFO** or **Edit NFO** to enter NFO content manually. Bearcat scans the saved content for
IMDb IDs every time it changes. For managed releases, the edited NFO is also written to the release
folder.

Automatic metadata refreshes do not overwrite manually entered metadata. To start a new lookup,
use **Delete release info and metadata**, then fetch the data again. The stored NFO
and extracted external IDs remain available for the next lookup.
