---
title: "Post Queue"
description: "Post completed uploads and mark them as done."
---

The post queue lists releases and collections with new uploads that you have not posted yet.
From there, you can prepare posts for forums and blogs, submit them through posting rules, or mark releases
as posted after sharing them yourself.

## Where to find it

Click the list icon next to the notification bell. Its badge shows how many releases and collections
still need posting.

![post-queue-badge.png](images/post-queue-badge.png)

The badge disappears when all entries are done.

![post-queue-page.png](images/post-queue-page.png)

## When something enters the queue

A release or collection shows up in the queue once it has a finished upload and its post content changed
after it was last marked as posted: a completed upload, a new link crypter container, a completed image upload,
or putting it back into the queue. Automatic posting uses the same rule.
Bearcat uses the latest completed upload per upload configuration. Older uploads are not listed separately.

Bearcat waits until all pending image uploads finish. If screenshots are configured for upload,
it waits for them to be created and uploaded too. Failed image uploads do not block the queue.

The queue has two sections:

- **Single releases**: releases uploaded outside a collection.
- **Collections**: new uploads made through collection slots. A TV season appears as one entry.

See [Release Collections](/release-collections/) for how collections and their upload slots work.

## Posting to a site from the queue

With [posting rules](/automatic-forum-posting/) configured, the **Automatic posting** section
for single releases and collections shows the matching rule and target for each distribution site.

Click **Post** to submit the post. **Post to all matched sites** posts to every remaining site with a matching rule.
The **Auto** badge shows that Bearcat posts to this site automatically.

After a reupload, or when you upload a new episode to a collection, existing posts show
**Post content is outdated**. Click **Update post** to replace the post. If automatic posting is blocked,
the section shows the reason instead of the site list.

![posting-from-post-queue.png](images/posting-from-post-queue.png)

Once all posts on the matching sites are created or updated, Bearcat marks the release or collection as posted
and removes it from the queue.

## Marking something as posted

Once you have posted a release, click **Mark as posted** on its entry to remove it from the list.

To put posted releases back into the queue, use the [bulk actions on releases](/bulk-release-actions/#post-queue).

## The guided workflow

Click **Start workflow** under single releases or collections to work through the entries one at a time.
Bearcat opens the first entry and shows your progress in the workflow bar.

In the release or collection header, use [**Post to site**](/posting-to-forums/) to prepare a draft,
or [**Render post**](/forum-post-templates/#render-a-post) from its arrow menu to copy the text.
Submit the post on the site, then return to the workflow bar.

![post-queue-toolbar.png](images/post-queue-toolbar.png)

The workflow bar gives you three actions:

- **Done & next** marks the current release as posted and takes you to the next one.
- **Skip** moves on without marking the current release, so it stays in the queue.
- **Leave workflow** ends the run and takes you back to the post queue page.

After the last entry, you return to the post queue. If all entries are done,
it shows **Nothing waiting to be posted**.

Click **Open** on an entry to start the workflow there.

## Turning the post queue off

Open **System > Configurations > Post queue** and disable the post queue to hide its header icon and stop counting pending items.
The queue page then shows a note instead of the lists. You can enable it again without restarting Bearcat.

![post-queue-config.png](images/post-queue-config.png)
