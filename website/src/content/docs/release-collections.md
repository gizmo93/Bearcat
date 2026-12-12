---
title: "Group Related Releases into Collections"
description: "Share upload settings and container links across related releases."
---

A release collection groups related releases, such as episodes of a TV season.

## Why you would use one

Set hosters, archive settings, and password policies for the whole collection, and gather its
download links in one link crypter container.

With [posting rules for collections](/automatic-forum-posting/), Bearcat posts whole collections automatically.
When you upload a new episode, Bearcat updates the existing post.

## How a collection is created

Enable **Collection detection** on a release template to create collections automatically.
Bearcat checks the name of each new release created from that template for a matching collection.

Choose how Bearcat groups releases:

- **Series episode pattern** groups names like `Show.S01E01` by show, season, and release variant.
  Bearcat ignores episode numbers and any episode titles it recognizes. It keeps `x264` and `x265`
  releases in separate collections, as well as versions with and without `UNCUT`.
- **Custom regex** lets you describe your own pattern when your names do not follow the usual
  series layout.

For a matching release, Bearcat creates a collection or adds it to an existing one. Releases from
different release groups can share a collection.
Find them under **Release collections**.

To add a release manually, open a collection and select **Add release**.

When a release is added, any existing uploads to a slot's hoster account or pool move into that slot,
and their links are added to its container. If the release already has an archive configuration with the
same name as the slot's, only uploads from that archive configuration count. If none exist yet, Bearcat
uploads the release using it.

## Upload slots

Open the collection and switch to **Upload slots**. A slot defines shared upload settings
for the releases in the collection. Choose:

- A name, such as "Rapidgator passworded".
- The hoster to upload to.
- The archive configuration to use for each release.
- Whether to restrict downloads to premium users, if supported by the hoster.
- A password policy for all releases in the slot.

A collection can have several slots, for example one per hoster.

## Container links

Use **Edit container link crypters** to gather a slot's links in one container, for example for a
whole season. The password and other crypter settings apply to all uploads in the slot.

## What you find inside a collection

![release-collection-detail.png](images/release-collection-detail.png)

### Header

The header shows the cover, the series title from the metadata source, the collection key, and the
series description. **Show more** expands a long description.

**Post to site** opens the [posting dialog](/posting-to-forums/). It is highlighted
while at least one release has an online hoster and the collection is not posted yet. Without an
active distribution site, only **Render post** is shown.

The `...` menu contains **Edit collection settings** for the content type and primary language,
**Edit metadata**, **Resolve metadata**, and **Correct metadata match**.

The status display shows progress for metadata, uploads, link containers, images, and posting.
Red marks a problem or an unfinished step. Click a step to open its tab.

### Series metadata

Bearcat uses active metadata sources such as TMDB and TheTVDB to find the series title,
description, and cover. Select **Resolve metadata** in the `...` menu to search again after
changing the name or language.

The primary language sets the language for titles and descriptions. Without a selection, the
provider's default applies. Bearcat searches using an IMDb ID from one of the releases, or by title.

If Bearcat found the wrong series, select **Correct metadata match** in the `...` menu.
Bearcat saves the corrected IDs as manual IDs for every release in the collection.
See
[Correct a wrong match](/release-information-and-metadata/#correct-a-wrong-match).

Use the metadata in post templates and upload the cover to your image hosters.
See [Release Information and Metadata](/release-information-and-metadata/) for lookup details.

### Overview

**Releases** shows each release with its episode number, such as `E01`, or `S01E01` for a collection
spanning several seasons. The bar shows how many hosters are online. Use a row's `...` menu to open
the release or remove it from the collection. Completed uploads stay with the removed release.

**Link containers** lists each slot's containers and the number of uploads they include.
**Not created yet** means the crypter has no container. You can delete failed containers here.
**Copy all links** copies one crypter's container URLs across all slots.

See [Posted locations](/posting-to-forums/#posted-locations) for the list at the bottom.

### Upload slots

![release-collection-upload-slots.png](images/release-collection-upload-slots.png)

Each row shows the link crypters of the slot, how many releases have an upload configuration for
it, and the state of its containers. Click a row to see the password policy, the upload counts and
every container with its link. Slots with a failed container are expanded when the page opens.

**Edit container link crypters** and **Delete upload slot** are in the `...` menu of a row.

### Images

Upload the series cover to your image hosters for use in posts. Configure this in either place:

- **On a release template:** enable collection detection, then add hosters under **Collection
  image upload configurations**. These settings apply to collections containing releases created from this template.
- **On a collection:** select **Add** on the **Images** tab and choose a hoster.

If you leave the name empty, Bearcat names the configuration after the hoster. You can rename
an existing entry. To use a different hoster, add a new image upload configuration.

Each entry shows its upload state. After uploading, it shows a preview and image links in different
sizes. Copy links individually or together, or use `imagelinks` in post templates. See [Post templates](/forum-post-templates/) for details.
