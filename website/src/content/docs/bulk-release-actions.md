---
title: "Bulk Actions on Releases"
description: "Change, extend or re-queue many releases at once from the release list."
---

Open **Releases** and tick the checkboxes of the releases you want to change. A bar with the bulk actions
appears at the bottom of the page.

## Selecting all hits

**Select all on page** selects every release on the current page. Once all of them are selected and the
search has more hits than one page, the bar shows **Select all N hits**. Click it to select every hit of
the current search across all pages. Without a filter, that is every release.

The bar then shows **All N hits**. Changing the search, toggling a single release, or **Deselect all**
ends this mode. Changing the page keeps it.

With all hits selected, only **Change** with **Add link crypter** and **Add image hoster**, and **Post queue**
are available.

## Change

**Change** opens a searchable list:

- **Release group**: moves the selected releases to another release group.
- **Primary language**: sets the primary language of the selected releases.
- **Add link crypter**: opens a dialog, see [Add link crypter](#add-link-crypter). Also available with all
  hits selected.
- **Add image hoster**: opens a dialog, see [Add image hoster](#add-image-hoster). Also available with all
  hits selected.

For release group and primary language, choose the new value next. The arrow at the top goes back to the
list.

## Add link crypter

Adds a link crypter to the upload configurations of the selected releases, for example after registering
a new crypter. Choose the link crypter, **Create container for** (**Each release separately** or **Release
(all hosters as mirrors)**), the password and the crypter options. Optional:

- **Only upload configurations of hoster**: limits the change to one hoster, including its account pools.
- **Put affected releases back into the post queue**: re-queues the releases that received the link
  crypter, with the rules of [Post queue](#post-queue).

Release templates are not changed. Add the link crypter there manually so new releases get it too.

The preview counts what changes. Skipped are video uploads, collection upload slots, and upload
configurations that already have this link crypter with **Each release separately** or **Release (all hosters as
mirrors)**. A link crypter used only for **The whole release collection** does not count. With **Release (all hosters as mirrors)**, releases that already use this link crypter for all hosters with other settings
are skipped too, because all members of that container need the same settings.

The containers for already completed uploads are created in the background as described in
[Link crypter containers](/upload-lifecycle/#5-link-crypter-containers). With **Each release separately**,
only uploads that are online get a container.

## Add image hoster

Adds an [image upload configuration](/account-settings/#image-upload-configuration) to the selected
releases, for example after registering a new image hoster. Choose the image hoster registration, an
optional name and what to upload. Without a name, the name of the registration is used. Optional:

- **Put affected releases back into the post queue**: re-queues the releases that received the image
  hoster, with the rules of [Post queue](#post-queue).

Release templates are not changed. Add the image hoster there manually so new releases get it too.

The preview counts what changes. Releases that already have an image upload configuration with this
registration are skipped. Image upload configurations of release collections do not count.

The images are uploaded automatically in the background: the cover if the release metadata has one, and
existing screenshots and the screenshot grid. If the release wants screenshots and has none yet, they are
generated first.

## Post queue

**Post queue** puts releases that were already marked as posted back into the
[post queue](/post-queue/). The dialog shows how many releases change and how many are skipped:

- **Never marked as posted**: there is nothing to reset.
- **No completed upload**: the release has no completed upload on an active account outside collection
  slots, so it would never show up in the queue.

The queue still waits for image uploads and link crypter containers as described in
[When something enters the queue](/post-queue/#when-something-enters-the-queue).
