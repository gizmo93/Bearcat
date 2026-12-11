---
title: "Postvorlagen"
description: "Foren- und Blogposts mit Platzhaltern für Releasedaten, Links und Bilder erstellen."
---

Schreibe deinen Post mit Platzhaltern für Releasename, NFO, Links und Bilder.
Bearcat setzt die Daten eines Releases oder einer Collection ein.

Du kannst das Ergebnis von Hand kopieren oder es von [Postingregeln](/de/automatic-forum-posting/) posten lassen.

![Postvorlagen](../images/forum-post-templates-page.png)

## Eine Vorlage erstellen

1. Öffne **Releaseeinstellungen > Postvorlagen** und klicke auf **+** neben dem Suchfeld.
2. Wähle den Typ: **Release**, **Releasecollection** oder **NFO**. Du kannst ihn später nicht ändern.
   [NFO-Vorlagen](#nfo-vorlagen) nutzen immer Klartext, deshalb entfällt der nächste Schritt.
3. Wähle das Ausgabeformat:

   | Ausgabeformat | Verwendung |
   | --- | --- |
   | **BBCode** | Foren |
   | **HTML** | [WordPress](/de/wordpress/) |
   | **Klartext** | Zum Kopieren von Text ohne Formatierung |

   Beim Posten auf einer Verteilungsseite kannst du nur Vorlagen im passenden Format auswählen:
   BBCode für Foren, HTML für WordPress.
4. Gib einen Namen ein, schreibe die Vorlage und drücke **Ctrl+S** (**⌘S** auf einem Mac), um zu speichern.

## Den Editor verwenden

Der Editor hat drei Bereiche: links deine Vorlagenliste und Variablen, in der Mitte der Editor und rechts
eine Livevorschau.

- **Variablen einfügen:** Klicke unter **Verfügbare Variablen** auf eine Variable, um sie an der Cursorposition einzufügen.
  Listen wie `uploads` fügen eine vollständige Schleife ein. Mit dem Suchfeld findest du eine Variable.

  ![Verfügbare Variablen](../images/forum-post-templates-variables-box.png)

- **Vorschau:** Wähle unter **Vorschau mit** ein Release. Die Vorschau aktualisiert sich während des Tippens.
  **Ausgabe** zeigt den fertigen Post, **Daten** zeigt alle Werte dieses Releases.
- **Fehler:** Die Statusleiste zeigt Syntaxfehler. Klicke darauf, um zur Zeile zu springen.

Bleibt ein Platzhalter in der Vorschau leer, prüfe den Tab **Daten**. Er zeigt, was das Release
tatsächlich enthält.

## Vorlagensyntax

Vorlagen verwenden [Scriban](https://scriban.github.io/docs/language/).

Einen Wert ausgeben:

```text
{{ release.name }}
```

Eine Liste durchlaufen:

```text
{{~ for upload in uploads ~}}
[B]{{ upload.name }}[/B]
{{~ end ~}}
```

Mit `~` entfernst du Leerraum um `for` und `end` aus der Ausgabe.
Für Werte innerhalb einer Zeile verwendest du `{{ }}` ohne `~`.

Einen Abschnitt nur anzeigen, wenn der Wert vorhanden ist:

```text
{{~ if release.nfo ~}}
[SPOILER="NFO"]{{ release.nfo }}[/SPOILER]
{{~ end ~}}
```

Ein vollständiges Beispiel mit NFO und Links von Linkcryptern:

```text
[CENTER]
[B]{{ release.name }}[/B]

[SPOILER="NFO"]{{ release.nfo }}[/SPOILER]

{{~ for upload in uploads ~}}
[B]{{ upload.name }}[/B]
{{~ for crypter in upload.link_crypters ~}}
[URL='{{ crypter.container_link }}']{{ crypter.name }}[/URL]
{{~ end ~}}
{{~ end ~}}
[/CENTER]
```

In Collectionvorlagen durchläufst du die Releases mit `{{~ for release in releases ~}}`.
`release.name`, `release.nfo` und die anderen Releasefelder verwendest du wie in Releasevorlagen.
Auch die übrigen Daten jedes Releases erreichst du über `release`: `release.release_info`,
`release.classification`, `release.uploads`, `release.link_crypters` und `release.imagelinks`.

Variablen für die Collection:

- `imagelinks` (ohne `release.`): die eigenen Bildlinks der Collection.
- `collection.main_video_total_size_bytes`: die Summe von `release.main_video.size_bytes` über alle Releases.
- `collection.audio_languages` und `collection.subtitle_languages`: die Audio- und Untertitelsprachen aller
  Releases zusammengefasst (siehe [Gut zu wissen](#gut-zu-wissen)). Als zweistellige Codes stehen sie auch in
  `collection.audio_language_codes` und `collection.subtitle_language_codes`.
- `collection.imdb_id`, `collection.tmdb_id` und `collection.tvdb_id`: die Serien-IDs aus den
  Releases (manuelle IDs haben Vorrang). Die zugehörigen `_url`-Variablen enthalten die Links.

```text
{{~ for release in releases ~}}
[B]{{ release.name }}[/B]
[IMG]{{ release.imagelinks.cover.full }}[/IMG]
{{~ for crypter in release.link_crypters ~}}
[URL='{{ crypter.container_link }}']{{ crypter.name }}[/URL]
{{~ end ~}}
{{~ end ~}}
```

Mit einer Schleife über `upload_slots` durchläufst du die Uploadslots der Collection.
`upload_slot.name` und `upload_slot.key` geben den Namen und Schlüssel des Slots aus.
Über `upload_slot.link_crypters` greifst du auf seine Container zu, die die Links aller
Releases in diesem Slot enthalten.

```text
{{~ for upload_slot in upload_slots ~}}
[B]{{ upload_slot.name }}[/B]
{{~ for crypter in upload_slot.link_crypters ~}}
[URL='{{ crypter.container_link }}']{{ crypter.name }}[/URL]
{{~ end ~}}
{{~ end ~}}
```

### Beschriftungen ausrichten

Mit `text.pad_right text breite zeichen` füllst du `text` rechts mit `zeichen` auf die angegebene Länge auf. So
richtest du Beschriftungen sauber untereinander aus:

```text
{{ text.pad_right "Title" 17 "." }}: {{ release.title }}
```

Das ergibt `Title............: ` gefolgt vom Titel. Als Füllzeichen ist genau ein einzelnes Zeichen erlaubt.

### Kompakte Medienfelder

Diese Felder unter `release.main_video` sind bereits für NFOs und kurze Releasebeschreibungen formatiert:

| Variable | Beispiel |
| --- | --- |
| `container_short` | `MKV`, `MP4` |
| `subtitle_summary` | `German Forced / Full, English Full (SRT)` (leer ohne Untertitel) |
| `video.rate_control` | `2pass`, `CRF`, `CBR` (leer, falls nicht in der Datei angegeben) |
| `video.bitrate_mbps` | `16.5` |
| `video.is_hdr` | `true` bei HDR, `false` bei SDR |
| `video.hdr_formats` | `Dolby Vision`, `HDR10+`, `HDR10`, `HLG` (Liste, leer bei SDR) |
| `audio.codec_short` | `AC3`, `E-AC3`, `DTS-HD MA`, `TrueHD Atmos` |
| `audio.channels_short` | `2.0`, `5.1` |
| `audio.language_name` | `German` (`Unknown`, wenn nicht gesetzt) |
| `subtitle.format_short` | `SRT`, `PGS`, `WebVTT` |
| `subtitle.language_name` | `German` (`Unknown`, wenn nicht gesetzt) |

`audio` und `subtitle` sind die Schleifenvariablen von `release.main_video.audio_streams` und
`release.main_video.subtitle_streams`. Die Sprachnamen in diesen Feldern sind immer auf Englisch.

Die HDR-Formate gibst du mit `{{ release.main_video.video.hdr_formats | array.join ", " }}` in einer Zeile aus,
z. B. `Dolby Vision, HDR10`.

`release.title` enthält den Titel des Films, der Serie oder des Spiels. Bearcat sucht ihn in dieser Reihenfolge:
zuerst in den Metadaten einer Mediendatenbank, dann in den Releaseinfos und zuletzt im geparsten Releasenamen.
Einträge, die identisch mit dem Releasenamen sind, werden dabei übersprungen.

### Ein Link für alle Hoster

Mit `link_crypters` greifst du auf die Container für **Release (alle Hoster als Mirrors)** zu.
Die Liste enthält einen Container pro Linkcrypter, mit denselben Feldern wie `upload.link_crypters`.
Jeder beteiligte Upload enthält den gemeinsamen Container auch in seiner Liste `upload.link_crypters`.

```text
{{~ for crypter in link_crypters ~}}
[URL='{{ crypter.container_link }}']{{ crypter.name }}[/URL]
{{~ end ~}}
```

### Videouploads

Für [Videouploads](/de/video-hosters/) kannst du in der Schleife
`{{~ for upload in uploads ~}}` zwei weitere Variablen verwenden:

- `upload.is_video_upload`: `true` bei einem Videoupload.
- `upload.embed_links`: eine Liste der Einbettungslinks in derselben Reihenfolge wie `upload.links`.
  Sie enthält bei Videouploads einen Eintrag und ist bei Archivuploads leer.

Bei Videouploads sind `upload.archive_format` und `upload.archive_password` leer.

```text
{{~ for upload in uploads ~}}
{{~ if upload.is_video_upload ~}}
{{~ for embed_link in upload.embed_links ~}}
[URL]{{ embed_link }}[/URL]
{{~ end ~}}
{{~ end ~}}
{{~ end ~}}
```

### Screenshots

Auf hochgeladene [Screenshots](/de/release-templates-and-automations/#screenshots) greifst du
wie auf Coverlinks zu: in Releasevorlagen über `imagelinks`, in Collectionvorlagen über `release.imagelinks`.
Jede Bilduploadkonfiguration hat dafür diese Felder:

- `imagelinks.<name>.screenshots`: die hochgeladenen Screenshots, nach Nummer sortiert.
  Jeder Eintrag enthält die Bildlinks `full`, `medium` und `thumbnail` in den Grössen des Bildhosters.
  `index` gibt die Nummer ab 1 an, `timestamp` die Videoposition als `hh:mm:ss`.
  Die Liste bleibt leer, bis der erste Screenshot hochgeladen ist.
- `imagelinks.<name>.screenshotgrid`: das Screenshotraster mit `full`, `medium` und `thumbnail`.
  Das Feld bleibt leer, bis das Raster hochgeladen ist.

```text
{{~ for screenshot in imagelinks.pixhost.screenshots ~}}
[URL={{ screenshot.full }}][IMG]{{ screenshot.thumbnail }}[/IMG][/URL]
{{~ end ~}}
[IMG]{{ imagelinks.pixhost.screenshotgrid.full }}[/IMG]
```

## NFO-Vorlagen

NFO-Vorlagen bestimmen das Aussehen [generierter NFOs](/de/release-information-and-metadata/#nfo-generieren).
Wenn du eine neue NFO-Vorlage anlegst, startet sie mit dem eingebauten Standardlayout. Dir stehen dieselben
Variablen zur Verfügung wie in Releasevorlagen, nur ohne `uploads`, `link_crypters` und `imagelinks`. Die
Ausgabe ist immer Klartext.

Für Posts oder Postingregeln kannst du NFO-Vorlagen nicht verwenden.

## Post rendern

Öffne ein Release oder eine Releasecollection und klicke im Pfeilmenü von **Auf Seite posten** auf
**Post rendern**. Ohne aktive Verteilungsseite erscheint **Post rendern** als eigener Button. Wähle eine
Vorlage, klicke auf **Post kopieren** und füge das Ergebnis in deinem Forum oder Blog ein.

![Einen Post rendern](../images/render-template.png)

## Gut zu wissen

- **Leere Werte:** Bei fehlenden Daten bleiben Platzhalter leer. Erstelle den Post erst, wenn Uploads und
  Linkcryptercontainer fertig sind, damit alle Links enthalten sind.
- **Bildlinks:** Verwende `{{ imagelinks.imgbb_cover.full }}` für eine Bilduploadkonfiguration namens
  `ImgBB Cover`. Bearcat wandelt den Namen in Kleinbuchstaben um und ersetzt Leerzeichen durch `_`. Alternativ verwendest du den ursprünglichen Namen: `{{ imagelinks["ImgBB Cover"].full }}`. Der Link erscheint, sobald das Bild hochgeladen ist.
- **Mediendaten:** `release.main_video` und `release.media_files` stammen aus den Videodateien von
  Managed Releases. Bearcat liest sie bei Releases, die aus einem Releasetemplate erstellt wurden,
  automatisch aus. Bei anderen Releases öffnest du den Tab **Releaseinfo** und wählst im `...`-Menü **Mediendaten extrahieren**.
- **Sprachen:** `release.audio_languages` und `release.subtitle_languages` enthalten die Sprachen der
  Audiospuren und Untertitel des Hauptvideos ohne Duplikate. Mit
  `{{ release.audio_languages | array.join ", " }}` gibst du sie kommagetrennt aus. Die Namen erscheinen in der
  Primärsprache des Releases (oder auf Englisch, wenn keine gesetzt ist). Kommt sie vor, steht sie zuerst. Die
  passenden zweistelligen Codes wie `de` findest du in `release.audio_language_codes` und
  `release.subtitle_language_codes`. Bei den Untertiteln berücksichtigt Bearcat zusätzlich externe
  Untertiteldateien im Releaseordner (`.idx`, `.srt`, `.ass`, `.ssa`, `.sup`): Bei `.idx` liest es die Sprachen
  aus der Datei, bei den übrigen Formaten erkennt es sie am Ende des Dateinamens (zum Beispiel `Movie.de.srt` oder
  `Movie.German.forced.srt`).
- **Uploadnamen:** Benenne deine Uploadkonfigurationen so, wie sie im Post erscheinen sollen, zum
  Beispiel `Rapidgator`. Dann kannst du `{{ upload.name }}` direkt verwenden.
- **Hosternamen:** `upload.hoster_name` zeigt den Hosternamen des letzten Uploads, zum Beispiel `Rapidgator`.
  `upload.hoster_registration_name` zeigt den Accountnamen und bleibt leer, bis ein Account zugewiesen ist.
- **Mehrere Foren:** Die BBCode-Unterstützung unterscheidet sich je nach Forum. Verwende bei Bedarf eine Vorlage pro Forum.
- **HTML-Vorlagen:** Bearcat sendet das gerenderte HTML unverändert. Maskiere Werte mit `| html.escape`.
  Ein Beispiel für den Blockeditor von WordPress findest du unter [WordPress](/de/wordpress/#vorlage).
