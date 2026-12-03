---
title: "Bulk Actions on Releases"
description: "Update multiple releases or release collections at once, add link crypters or image hosters, or put them back into the post queue."
---

Open **Releases** and tick the checkboxes of the releases you want to edit. A bar with the bulk actions appears at
the bottom of the page.

## Selecting all hits

Click **Select all on page** to select every release on the current page. If your search spans more than one page,
the bar then offers an option to select every result (for example, **Select all 120 hits**). Click it to select
all matching releases across every page. Without an active filter, that includes all releases.

![bulk-actions-select-all-hits.png](images/bulk-actions-select-all-hits.png)

While this selection is active, the bar shows something like **All 120 hits**. Changing the search, deselecting a
single release, or clicking **Deselect all** ends this selection. Moving to another page keeps it active.

When all hits are selected, only **Add link crypter** and **Add image hoster** (under **Change**) and **Post queue**
remain available.

![bulk-actions-all-hits-selected.png](images/bulk-actions-all-hits-selected.png)

## Change

Click **Change** to update the selected releases:

- **Release group**: moves the releases to another release group.
- **Primary language**: sets the primary language of the releases.
- **Add link crypter**: adds an additional link crypter to the releases (see [Add link crypter](#add-link-crypter)).
- **Add image hoster**: adds an additional image hoster to the releases (see [Add image hoster](#add-image-hoster)).

![bulk-actions-change-menu.png](images/bulk-actions-change-menu.png)

For **Release group** and **Primary language**, just pick the new value in the next step.

## Add link crypter

Use this dialog to add a link crypter to the upload configurations of the selected releases, for example after
registering a new crypter. Pick the link crypter, set **Create container for** to either **Each release
separately** or **Release (all hosters as mirrors)**, and set the password and crypter options.

![bulk-actions-add-link-crypter.png](images/bulk-actions-add-link-crypter.png)

There are also two optional settings:

- **Only upload configurations of hoster**: limits the change to one hoster, including its account pools.
- **Put affected releases back into the post queue**: puts the updated releases back into the post queue using the
  rules under [Post queue](#post-queue).

Release templates are not changed. Add the link crypter there manually so future releases get it as well.

The preview shows how many releases and upload configurations will be updated and what will be skipped:

- Video uploads and collection upload slots.
- Upload configurations that already use this link crypter for **Each release separately** or **Release (all hosters
  as mirrors)**. Using it only for **The whole release collection** does not count.
- When using **Release (all hosters as mirrors)**: releases that already use this link crypter for all hosters with
  different settings, because a shared container requires the same settings across all hosters.

Bearcat creates containers for already completed uploads automatically in the background (see
[Link crypter containers](/upload-lifecycle/#5-link-crypter-containers)). With **Each release separately**, only
uploads that are currently online get a container.

## Add image hoster

Use this dialog to add an [image upload configuration](/account-settings/#image-upload-configuration) to the
selected releases, for example after registering a new image hoster. Pick the image hoster registration, enter an
optional name, and choose which images to upload. If you leave the name empty, Bearcat uses the name of the
registration.

![bulk-actions-add-image-hoster.png](images/bulk-actions-add-image-hoster.png)

Enable **Put affected releases back into the post queue** if you want the updated releases to show up in the post
queue again (using the rules under [Post queue](#post-queue)).

Release templates are not changed. Add the image hoster there manually so future releases get it as well.

The preview shows how many releases will be updated and how many will be skipped. Releases that already have an
image upload configuration for this registration are skipped. Image upload configurations on release collections do
not count.

Bearcat uploads the selected images automatically in the background: the cover (if the release metadata includes
one) as well as existing screenshots and the screenshot grid. If screenshots are enabled for the release but have
not been created yet, Bearcat generates them first.

## Post queue

Click **Post queue** to bring releases that were already marked as posted back into the [post queue](/post-queue/).
The dialog shows how many releases will be queued again and how many will be skipped:

- **Never marked as posted**: the release was never marked as posted, so there is nothing to reset.
- **No completed upload**: the release has no completed upload on an active account outside collection slots, so it
  would not show up in the queue anyway.

![bulk-actions-post-queue.png](images/bulk-actions-post-queue.png)

A release only appears in the queue once all pending image uploads and link crypter containers are done (see also
[When something enters the queue](/post-queue/#when-something-enters-the-queue)).

## Release collections

Open **Release collections** and tick the checkboxes of the collections you want to edit. Selection in the bottom
bar works the same way as for releases, including selecting all search hits. While all hits are selected,
**Delete** is not available.

![bulk-actions-release-collections.png](images/bulk-actions-release-collections.png)

### Add link crypter

Use **Change > Add link crypter** to add a link crypter with your chosen password and options to every upload slot
of the selected collections. There is no **Create container for** setting here, because Bearcat always creates one
container per upload slot.

**Only upload slots with hoster** limits the change to slots where at least one upload configuration uses that
hoster or one of its account pools. Upload slots that already use this link crypter are skipped as a whole.
Individual video uploads inside a slot are skipped as well.

Releases added to the collection later get the link crypter automatically through their upload slot. Bearcat
creates containers for already completed uploads in the background.

### Add image hoster

Use **Change > Add image hoster** to add an image upload configuration for the collection cover. Bearcat uploads
the cover automatically in the background.

Collections that already have an image upload configuration for this registration are skipped. Image upload
configurations on the individual releases in the collection do not count. Release templates are not changed: add
the image hoster to their collection image upload configurations manually so future collections get it as well.

### Post queue

Click **Post queue** to bring collections that were already marked as posted back into the
[post queue](/post-queue/). Collections that were never marked as posted, or that have no completed upload in an
upload slot on an active account, are skipped.

You can also put the affected collections back into the post queue right from **Add link crypter** and
**Add image hoster**, using the same rules.
