---
title: "Bulk Actions on Releases"
description: "Change or re-queue many releases at once from the release list."
---

Open **Releases** and tick the checkboxes of the releases you want to change. A bar with the bulk actions
appears at the bottom of the page.

## Selecting all hits

**Select all on page** selects every release on the current page. Once all of them are selected and the
search has more hits than one page, the bar shows **Select all N hits**. Click it to select every hit of
the current search across all pages. Without a filter, that is every release.

The bar then shows **All N hits**. Changing the search, toggling a single release, or **Deselect all**
ends this mode. Changing the page keeps it.

With all hits selected, only **Post queue** is available.

## Change

**Change** opens a searchable list:

- **Release group**: moves the selected releases to another release group.
- **Primary language**: sets the primary language of the selected releases.

Choose an entry, then choose the new value. The arrow at the top goes back to the list.

## Post queue

**Post queue** puts releases that were already marked as posted back into the
[post queue](/post-queue/). The dialog shows how many releases change and how many are skipped:

- **Never marked as posted**: there is nothing to reset.
- **No completed upload**: the release has no completed upload on an active account outside collection
  slots, so it would never show up in the queue.

The queue still waits for image uploads and link crypter containers as described in
[When something enters the queue](/post-queue/#when-something-enters-the-queue).
