---
title: "Releaseinformationen und Metadaten"
description: "Metadatenquellen einrichten, Sprachen wählen und Releaseinformationen bearbeiten."
---

Bearcat speichert drei Arten von Informationen zu einem Release:

- **Releaseinformationen** stammen aus Scenedatenbanken: Releasename, Grösse, Video- und Audiotyp,
  Datenbanklinks und weitere Angaben zum Release.
- **Metadaten** beschreiben den Film, die Serie oder das Spiel: Titel, Genre, Beschreibung, Coverbild und Anbieterlink.
- **Mediendaten** werden mit MediaInfo aus den lokalen Videodateien gelesen. Sie enthalten Codecs,
  Auflösung, Laufzeit, Audiospuren und Untertitelspuren. Externe Untertiteldateien im Releaseordner
  (`.idx`, `.srt`, `.ass`, `.ssa`, `.sup`) erkennt Bearcat ebenfalls.
  Bearcat liest auch DVD- und Blu-ray-Images (`.iso`). Bei Blu-ray-Images liest es die Hauptplaylist
  mit 7-Zip, ohne das Image einzuhängen.
  Dafür braucht es 7-Zip 23.01 oder neuer; p7zip 17 und älter kann Blu-ray-Images nicht lesen.

Zum Beispiel kombiniert Bearcat Sceneinfos von xREL mit Titel, Beschreibung und einem höher
aufgelösten Cover von TMDB.

## Quellen konfigurieren

Öffne **Registrierungen > NFO-Datenbankregistrierungen** in der Seitenleiste, um Quellen für Sceneinfos
und NFO-Dateien zu aktivieren:

- **xREL** deckt deutsche Scenereleases gut ab.
- **SRRDB** deckt auch viele englische und internationale Scenereleases ab und kann NFO-Dateien
  und IMDb-IDs liefern.
- **PreDB** hat eine ähnliche Abdeckung wie SRRDB, aber strengere API-Limits. Sind beide aktiviert,
  fragt Bearcat für NFO-Dateien zuerst SRRDB ab.

![nfo-database-setup.png](../images/nfo-database-setup.png)

xREL, SRRDB und PreDB benötigen keine Zugangsdaten.

Öffne **Registrierungen > Metadatenquellen**, um Anbieter für Film-, TV- und Spielmetadaten zu registrieren:

| Anbieter | Metadaten | Zugangsdaten |
| --- | --- | --- |
| **The Movie Database (TMDB)** | Filme, TV-Serien und Folgen | API-Schlüssel |
| **TheTVDB** | TV-Serien | API-Schlüssel |
| **Steam** | Spiele | Keine |

![mediametadata-sources.png](../images/mediametadata-sources.png)

Prüfe nach dem Speichern mit **Login testen**, ob die Verbindung funktioniert.

Bearcat fragt die aktiven Anbieter in einer festen Reihenfolge ab und verwendet den ersten Treffer.
Für das Cover hat der Metadatenanbieter Vorrang. Fehlende Angaben ergänzt Bearcat aus der Scenedatenbank.

## Primärsprache

Setze bei einem Release oder einer Collection eine Primärsprache, um übersetzte Titel und
Beschreibungen von den Metadatenanbietern anzufordern.

Wähle die Sprache beim Erstellen oder Bearbeiten eines Releases oder einer Collection.
In einer Ordnerautomatisierung kannst du sie für alle neuen Releases vorgeben, zum Beispiel Deutsch
für das Ordnermuster `*.GERMAN.*`.

![folder-automation-language.png](../images/folder-automation-language.png)

Bearcat leitet keine Sprache aus Releasenamen ab. Ist keine gesetzt, verwendet der Metadatenanbieter
seine Standardsprache.

Die Liste der Ordnerautomatisierungen zeigt die Sprache jeder Automatisierung. Filtere auf
**Releases** nach einer Sprache oder wähle **<Nicht gesetzt>**, um Releases ohne Sprache zu finden.
Du kannst auch mehrere Releases auswählen und ihre Sprache gemeinsam setzen oder entfernen.

![releases-page-search-and-change-language.png](../images/releases-page-search-and-change-language.png)

## So ruft Bearcat die Daten ab

1. NFO aus dem Releaseordner lesen oder aus einer aktiven NFO-Datenbank laden.
2. Sceneinfos aus den aktiven NFO-Datenbanken abrufen.
3. IMDb-IDs aus dem NFO und den Ergebnissen von xREL oder SRRDB auslesen.
4. Metadaten über eine IMDb-ID und (falls gesetzt) die Primärsprache suchen. Ohne passende ID sucht Bearcat nach dem Titel und weiteren Angaben aus dem Releasenamen.

Bei Collections sucht Bearcat nach einer TV-Serie über eine manuelle TMDB- oder TVDB-ID oder eine
IMDb-ID aus den enthaltenen Releases. Ohne passende ID sucht Bearcat nach dem Collectionnamen.

Die Hintergrundaufgabe **Release info resolution** ergänzt fehlende Daten automatisch. Du kannst diese
Aktionen auch manuell im Tab **Releaseinfo** starten.

## Der Tab Releaseinfo

![release-info-tab-and-settings.png](../images/release-info-tab-and-settings.png)

Der Tab zeigt Metadaten und Sceneinfos getrennt. Verfügbare Aktionen:

- **Aktualisieren** lädt die aktuellen Daten aus Bearcats Datenbank neu.
- **Releaseinfo bearbeiten** öffnet den manuellen Editor.
- **Auflösen** enthält:
  - **Jetzt auflösen**: sucht nach Sceneinfos und einem offiziellen NFO (sichtbar, wenn noch keine Sceneinfos
    vorhanden sind oder das NFO generiert wurde).
  - **Metadaten abrufen**: fragt die aktiven Metadatenquellen erneut ab.
  - **Metadatenzuordnung korrigieren**: öffnet den Dialog, um eine falsche Zuordnung anzupassen.
- **NFO** bietet je nach Zustand unterschiedliche Aktionen:
  - Ohne gespeichertes NFO: **NFO hinzufügen** und **NFO generieren**.
  - Mit gespeichertem NFO: **NFO bearbeiten**, **NFO-Datei speichern** (nur bei Releases mit Releaseordner ohne
    vorhandene `.nfo`-Datei) sowie bei einem generierten NFO zusätzlich **NFO neu generieren** und
    **Generiertes NFO löschen**.

Im `...`-Menü kannst du das Cover herunterladen, Mediendaten extrahieren oder die ermittelten
Releaseinformationen und Metadaten löschen.

Ist ein NFO gespeichert, zeigt Bearcat den Inhalt direkt im Tab samt Kopierbutton an. Generierte NFOs tragen die
Markierung **Generiert**.

Jede externe IMDb-ID erscheint einmal mit allen Quellen, die sie gefunden haben.

## NFO generieren

Für Releases ohne offizielles NFO, zum Beispiel P2P-Releases, erstellt **NFO generieren** ein kurzes NFO aus den
Mediendaten des Hauptvideos. Extrahiere dafür zuerst die Mediendaten. Solange keine Mediendaten vorhanden sind,
bleibt der Eintrag deaktiviert.

Das Layout stammt aus einer [NFO-Vorlage](/de/forum-post-templates/#nfo-vorlagen). Hast du keine eigene
NFO-Vorlage angelegt, nutzt Bearcat das eingebaute Standardlayout. Gibt es mehrere Vorlagen, wählst du die
gewünschte direkt im Menü **NFO** aus.

![generate-nfo-menu.png](../images/generate-nfo-menu.png)

- Ein generiertes NFO wird als **Generiert** markiert und zählt in der [Qualitätsprüfung](/de/quality-gates/) unter
  **Erforderliche Releaseinfos** als vorhandenes NFO.
- Bearcat schreibt es nicht automatisch in den Releaseordner. Brauchst du es als Datei (etwa für eine Prüfung mit
  dem Dateimuster `*.nfo`), wähle **NFO > NFO-Datei speichern**.
- Die Hintergrundaufgabe sucht nicht allein deshalb erneut, weil ein NFO generiert wurde. Über
  **Auflösen > Jetzt auflösen** kannst du jederzeit manuell nach einem offiziellen NFO suchen. Findet eine Suche ein
  offizielles NFO, ersetzt es das generierte automatisch.
- Mit **NFO > NFO neu generieren** erstellst du das NFO neu, zum Beispiel nachdem du die Vorlage angepasst hast.
- Mit **NFO > Generiertes NFO löschen** entfernst du es wieder. Falls du es zuvor als Datei im Releaseordner
  gespeichert hast, bleibt diese Datei bestehen und wird beim nächsten Auflösen als offizielles NFO eingelesen.
- Sobald du ein generiertes NFO bearbeitest, behandelt Bearcat es als manuelles NFO.

![generated-nfo.png](../images/generated-nfo.png)

## Falsche Zuordnung korrigieren

Hat Bearcat den falschen Film, die falsche Serie oder das falsche Spiel gefunden, wähle
**Auflösen > Metadatenzuordnung korrigieren** und gib die ID oder den Link zum richtigen Eintrag ein. Bearcat zeigt
eine Vorschau. Klicke auf **Übernehmen**, um die Metadaten zu ersetzen.

![correct-metadata-match-dialog.png](../images/correct-metadata-match-dialog.png)

| Bereich | Aufrufen über | Erlaubte Eingabe |
| --- | --- | --- |
| Release | Tab **Releaseinfo** | ID oder URL von IMDb, URL von TMDB, URL von Steam oder SteamDB |
| Collection | `...`-Menü auf der Collectionseite | ID oder URL von IMDb, Serienlink von TMDB, Serienlink von TVDB |

Der Link muss zum Inhaltstyp passen. Verwende bei TMDB einen Filmlink für Filme und einen Serienlink
für Folgen oder Collections. Für Spiele verwendest du einen Link von Steam oder SteamDB.

Bearcat speichert die ID aus deiner Eingabe und die IMDb-ID des Anbieters als manuelle IDs.
Diese haben Vorrang vor IDs aus dem NFO, von xREL, SRRDB oder einem Metadatenanbieter.

Bei einer Collection speichert Bearcat die korrigierten IDs bei allen enthaltenen Releases und
ersetzt dabei deren bisherige manuelle IDs von IMDb, TMDB und TVDB. Die Collection muss dafür mindestens
ein Release enthalten.

Um eine Korrektur rückgängig zu machen, öffne den Dialog erneut und wähle **Korrektur entfernen**.
Bearcat löscht die manuellen IDs und sucht die Metadaten erneut. Bei einer Collection entfernt es die
manuellen IDs von IMDb, TMDB und TVDB aus allen enthaltenen Releases.

## Manuelle Eingabe

Findet kein Anbieter einen Treffer, gib die Werte mit **Releaseinfo bearbeiten** manuell ein. Du kannst auch eine
IMDb-ID oder IMDb-URL eingeben. Bearcat speichert diese ID getrennt von den IDs aus dem NFO, xREL oder SRRDB.

Mit **NFO hinzufügen** oder **NFO bearbeiten** gibst du NFO-Inhalt manuell ein. Bearcat durchsucht den gespeicherten Inhalt
bei jeder Änderung nach IMDb-IDs. Bei Managed Releases wird das bearbeitete NFO auch in den Releaseordner
geschrieben.

Eine automatische Aktualisierung überschreibt manuell eingegebene Metadaten nicht. Für eine neue Suche
klicke auf **Releaseinfos und Metadaten löschen** und rufe die Daten erneut ab. Das gespeicherte NFO
und die extrahierten externen IDs bleiben für die nächste Suche erhalten.
