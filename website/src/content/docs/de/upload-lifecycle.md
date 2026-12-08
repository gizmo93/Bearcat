---
title: "Automatische Uploads, Linkprüfungen und Reuploads"
description: "Der Ablauf vom ersten Upload bis zum Reupload: Archive, Linkcontainer, Linkprüfungen und Aufräumen."
---

Sobald du eine Uploadkonfiguration hinzufügst, bereitet Bearcat das Archiv vor, lädt es hoch und prüft die Links.
In der Releasegruppe aktivierst du bei Bedarf automatische Reuploads für Dateien, die offline gehen.

<details>
<summary>Uploadablauf anzeigen</summary>

```mermaid
flowchart TD
    Release[Release und Uploadkonfiguration] --> Cooldown[Cooldown und Qualitätsprüfung]
    Cooldown --> Archive[Archiv verwenden, wiederherstellen oder erstellen]
    Archive --> Upload[Dateien hochladen]
    Upload --> Containers[Linkcryptercontainer erstellen oder aktualisieren]
    Containers --> Checks[Links regelmässig prüfen]
    Checks --> Offline{Dateien offline?}
    Offline -- Nein --> Checks
    Offline -- Ja --> Reupload[Manueller oder automatischer Reupload]
    Reupload --> Archive
```

</details>

## 1. Release und Uploadkonfiguration

Öffne ein Release und gehe zu **Uploads > Konfiguration**. Mit **Hinzufügen** legst du eine
Uploadkonfiguration an. Darin wählst du die Archivkonfiguration und das Uploadziel:
eine einzelne Hosterregistrierung oder einen [Accountpool](/de/account-pools/).
Optional wählst du Linkcrypterkonfigurationen dazu.

Erstelle für jeden Hoster eine eigene Uploadkonfiguration. Du kannst auch mehrere Konfigurationen für
denselben Hoster anlegen, etwa mit unterschiedlichen Partgrössen.

Mit der Uploadquelle **Videodatei** lädt Bearcat das Hauptvideo direkt zu einem
[Videohoster](/de/video-hosters/) hoch. Diese Uploads starten im Status `Pending` und überspringen
`WaitingForArchive` und die Archiverstellung.

## 2. Der erste Upload

Der **Cooldown für initiale Uploads** beginnt mit der Erstellung des Releases.
Unter **System > Konfigurationen > Initiale Uploads** stellst du die Wartezeit ein (Standard: `5` Minuten).

Sobald der Cooldown abgelaufen ist und eine Uploadkonfiguration existiert, plant Bearcat den ersten
Upload bei der nächsten Prüfung ein. Mit `0` Minuten entfällt die Wartezeit.
Das Release muss ausserdem die [Qualitätsprüfungen](/de/quality-gates/) bestehen oder manuell freigegeben sein.

Du kannst die Wartezeit für ein Release überspringen: Klicke oben auf der Releasedetailseite auf
**Uploads jetzt starten**. Die Schaltfläche erscheint, wenn für mindestens eine Uploadkonfiguration noch
kein Upload erstellt wurde. Bearcat erstellt die fehlenden Uploads sofort und packt die Dateien beim
nächsten Durchlauf der Archiverstellung. Die Qualitätsprüfungen gelten weiterhin. Du kannst die Uploads
auch über die [REST-API](/de/rest-api/) starten.

## 3. Archiv erstellen

Für jeden wartenden Upload stellt Bearcat ein Archiv bereit:

1. Wenn möglich, ein fertiges Archiv derselben Archivkonfiguration wiederverwenden. Liegt das Archiv in einem
   [Speicherordner](/de/archive-storage-folders/#reuploads), liest Bearcat es direkt dort oder kopiert die
   hochzuladenden Dateien je nach Einstellung zuerst in eine temporäre lokale Arbeitskopie.
2. Fehlende lokale Dateien von einem konfigurierten [Mirrorhoster](/de/mirror-downloads/) wiederherstellen.
3. Wenn beides nicht möglich ist, ein neues Archiv aus dem Releaseordner erstellen.

Ist ein Speicherordner nicht erreichbar, schlägt die Wiederherstellung fehl. Prüfe dann die Verbindung
zum Laufwerk oder zur Freigabe. Siehe [Reuploads aus Speicherordnern](/de/archive-storage-folders/#reuploads).

Neu packen kann Bearcat nur [Managed Releases](/de/release-types/).
Unmanaged Releases brauchen lokale Archivdateien oder einen verfügbaren Mirror.

Die Archivkonfiguration legt Archiver, Ausgabeordner, Dateinamenpräfix, Passwort und Partgrösse fest.
Dazu kommen zwei Packoptionen:

- **Releaseordner als Stammordner packen** (Standard: an): Das Archiv enthält einen Ordner mit dem Namen
  des Releaseordners auf der Festplatte. Wenn deaktiviert, wird der Inhalt des Releaseordners direkt
  auf oberster Ebene ins Archiv gepackt.
- **Noncedatei erstellen** (Standard: an): Bearcat packt eine zufällige `__nonce.txt` mit. Siehe
  [Die Noncedatei und Repackaging](#die-noncedatei-und-repackaging).

Änderungen an diesen Optionen gelten nur für danach erstellte Archive.
Du kannst ausserdem [zusätzliche Archivinhalte](/de/additional-archive-contents/) zuweisen, zum Beispiel
eine Textdatei mit einem Empfehlungslink, die Bearcat in jedes neu erstellte Archiv aufnimmt.

Nach dem Packen hat das Archiv den Status `Created` und der Upload `Pending`.

Schlägt das Packen fehl, erhält das Archiv den Status `CreationFailed` und der Upload `Failed`.
Bearcat löscht die unvollständigen Archivdateien und speichert den Fehler beim Upload.
Du kannst danach einen manuellen Reupload erstellen oder den fehlgeschlagenen Upload löschen.

Den Archiveintrag löschst du in den Archivdetails über **Fehlgeschlagenes Archiv löschen**.

Für Reuploads muss Bearcat eventuell die Archivhashes ändern oder die Dateien neu packen. Details unter
[Archivwiederverwendung und Repackaging](#archivwiederverwendung-und-repackaging).

### Laufende Archiverstellung abbrechen

Auf der Startseite **Home** kannst du im Bereich **Archive** laufende Archiverstellungen abbrechen.
Das gilt auch während der MD5-Berechnung oder der Hashänderung eines wiederverwendeten Archivs.

- **Neues Archiv:** Bearcat löscht das Archiv und seine Dateien.
- **Wiederverwendetes Archiv:** Das Archiv bleibt erhalten. Dateien, deren Hashänderung nicht abgeschlossen wurde, erhalten neue Hashes,
  bevor das Archiv dem nächsten Upload zugewiesen wird.

In beiden Fällen wechseln die Uploads, die auf dieses Archiv warten, auf `Canceled`. Erstelle einen manuellen Reupload, wenn
du es erneut versuchen willst. Wenn du Bearcat beendest, wird eine unterbrochene Archiverstellung
beim nächsten Start fortgesetzt oder das Archiv neu gepackt.

## 4. Upload zum Hoster

Die Hintergrundaufgabe **Archive upload** startet Uploads im Status `Pending` und setzt sie auf `Uploading`.

| Ergebnis | Uploadstatus | Onlinestatus |
| --- | --- | --- |
| Alle Dateien hochgeladen | `Completed` | `Online` |
| Einige Dateien fehlgeschlagen | `Failed` | `PartiallyOnline` |

Bearcat speichert für erfolgreiche Uploads einen Zeitstempel. Den Fortschritt verfolgst du auf der Releasedetailseite
unter **Uploads > Verlauf**. **Übersicht** zeigt den neuesten Upload jeder Uploadkonfiguration.

### Startreihenfolge

Sobald ein Uploadplatz frei wird, lädt Bearcat die nächste Datei hoch. Dabei gilt diese Reihenfolge:

1. Manuell priorisierte Uploads, der zuletzt priorisierte zuerst.
2. Uploads, die bereits Dateien hochladen.
3. Die übrigen Uploads, je nach Einstellung unter **Konfigurationen > Startreihenfolge der Uploads**:
   - **Älteste zuerst** (Standard): Uploads starten in der Reihenfolge, in der sie erstellt wurden.
   - **Initiale Uploads vor Reuploads**: Erst starten die initialen Uploads, dann die Reuploads. Innerhalb jeder Gruppe starten die ältesten zuerst.

Ein Upload gilt als Reupload, wenn beim Erstellen bereits ein anderer Upload desselben Releases abgeschlossen war.

Ist **Konfigurationen > Nach Releasedownloads sortieren** aktiviert (standardmässig aus), starten in Schritt 3 zuerst
Uploads von Releases mit mehr Downloads. Bei **Initiale Uploads vor Reuploads** gilt das innerhalb jeder Gruppe.
Bei **Älteste zuerst** landen initiale Uploads meist hinter Reuploads mit Downloads, weil sie selbst noch keine haben.

Bearcat addiert dafür pro Upload des Releases die höchste Downloadzahl einer Datei laut Hoster und liest den Wert aus,
sobald ein Upload in die Warteschlange kommt. Da Hoster Downloads unterschiedlich zählen, ist die Reihenfolge nur ungefähr.
Die Releasedetailseite zeigt die Zahl im Kopfbereich; fährst du mit der Maus darüber, siehst du, wie sie sich zusammensetzt.

![Einstellung Startreihenfolge der Uploads unter Konfigurationen > Uploadparallelität](../images/upload-start-order-setting.png)

![Tooltip der Releasedownloads auf der Releasedetailseite](../images/release-downloads-tooltip.png)

Klicke auf der Startseite **Home** im Bereich **Uploads** neben einem Upload auf **Upload priorisieren**, damit er Vorrang bekommt.
Auf der Releasedetailseite findest du dieselbe Aktion unter **Uploads > Verlauf** im Menü `...`.
Du kannst Uploads im Status `Pending` oder `Uploading` priorisieren. Die Änderung wirkt nach wenigen Sekunden.
Laufende Dateiuploads werden nicht unterbrochen. Mit **Priorisierung entfernen** gilt für den Upload wieder die normale Reihenfolge.

![Priorisierter Upload und Button zum Priorisieren auf der Aktivitätsseite](../images/activity-upload-prioritization.png)

## 5. Linkcryptercontainer

Nach einem erfolgreichen Upload erstellt Bearcat für jede aktive Linkcrypterkonfiguration einen
Container mit den Downloadlinks. Schlägt das fehl, erscheint der Fehler am Container und als Benachrichtigung.

Mit einer [Releasecollection](/de/release-collections/) sammelst du Links mehrerer Releases
in einem gemeinsamen Container, etwa für eine TV-Staffel.

In der Linkcrypterkonfiguration wählst du unter **Container erstellen für**, welche Links der Container enthält:

| Container erstellen für | Inhalt des Containers |
| --- | --- |
| **Jedes Release einzeln** | Ein Container pro Uploadkonfiguration mit den Links ihres neuesten Uploads. |
| **Release (alle Hoster als Mirrors)** | Ein Container pro Release und Linkcrypter. Jede Uploadkonfiguration mit dieser Einstellung fügt ihren neuesten abgeschlossenen Upload als Mirror hinzu. |
| **Die ganze Releasecollection** | Ein Container pro Uploadslot der Collection (siehe [Releasecollections](/de/release-collections/)). |

![Container erstellen für in der Linkcrypterkonfiguration](../images/add-link-crypter-container-dialog.png)

Du kannst auch [bestehende Linkcrypterordner importieren](/de/import-link-crypter-folders/),
um Releases aus FileCrypt-, Hide.cx- oder ToLink-Ordnern anzulegen.

Bei **Release (alle Hoster als Mirrors)** müssen Passwort, Captcha, Containerdownload und Click'n'Load in allen
Uploadkonfigurationen des Releases gleich sein. Sonst markiert Bearcat den Container als fehlgeschlagen und
schickt eine Benachrichtigung. FileCrypt und Hide.cx unterstützen Mirrors. ToLink gruppiert die Links nach den Hostern, die es erkennt,
und zeigt andere Hoster als `unknown`. Bei KeepLinks stehen alle Links in einer Liste.

![Container für alle Hoster auf der Releasedetailseite](../images/release-all-hosters-link-containers.png)

![Container für alle Hoster auf FileCrypt mit einem Mirror pro Hoster](../images/filecrypt-all-hosters-container.png)

![Container für alle Hoster auf ToLink mit einem Tab pro erkanntem Hoster](../images/tolink-all-hosters-container.png)

## 6. Onlineprüfungen

Bearcat prüft die hochgeladenen Dateien regelmässig, frühestens alle 30 Minuten.
Jeder Durchlauf prüft bis zu 100 Uploads pro Hosterregistrierung, zuerst die am längsten nicht geprüften.
Bei vielen Uploads auf einer Hosterregistrierung kann eine vollständige Runde länger als 30 Minuten dauern.

| Onlinestatus | Bedeutung |
| --- | --- |
| `Online` | Alle Dateien sind online. |
| `PartiallyOnline` | Einige Dateien sind offline. |
| `Offline` | Alle Dateien sind offline. |

Schlägt eine Prüfung fehl, bleibt der bisherige Onlinestatus erhalten.
Bei anhaltenden Fehlern erhältst du eine Benachrichtigung pro Hosterregistrierung.
Weitere Meldungen folgen erst, wenn du diese erledigt hast.

Bei einem Captcha benachrichtigt dich Bearcat. Bei ungültigen Zugangsdaten deaktiviert es die
Hosterregistrierung. Korrigiere die Daten und aktiviere sie wieder. Das gilt auch für Fehler beim Hochladen.

## 7. Automatische Reuploads

Bearcat erstellt einen automatischen Reupload, wenn alle diese Bedingungen erfüllt sind:

- Die Releasegruppe hat automatische Reuploads aktiviert.
- Der Upload gilt gemäss dem Reuploadauslöser des Hosters als offline (siehe unten).
- Jede hochgeladene Datei wurde mindestens einmal geprüft.
- Die Wartezeit **Stunden bis Reupload** ist abgelaufen.
- Für dieselbe Uploadkonfiguration gibt es keinen blockierenden Ersatzupload.
- Das Release hat die [Qualitätsprüfungen](/de/quality-gates/) bestanden oder wurde manuell freigegeben.

Ein Ersatzupload blockiert weitere Reuploads, solange er `Online` ist oder den Status `Pending`,
`Uploading`, `WaitingForArchive`, `Failed` oder `CancellationRequested` hat.

Jeder Durchlauf erstellt bis zu 100 automatische Reuploads. Weitere fällige Reuploads folgen in den nächsten Durchläufen.

Ist ein Reupload fällig, erstellt Bearcat einen neuen Uploadeintrag für dieselbe Uploadkonfiguration:

```text
WaitingForArchive -> Pending -> Uploading -> Completed
```

Wird dasselbe Archiv wiederverwendet, übernimmt Bearcat die noch verfügbaren Links und lädt nur
die fehlenden Dateien hoch. Ein neu gepacktes Archiv muss vollständig hochgeladen werden,
da seine Parts nicht mit den alten zusammenpassen.

### Overrides pro Hoster

In der Hosterregistrierung kannst du [Reuploadoverrides](/de/account-settings/#reuploadoverrides-pro-hoster) setzen:

| Einstellung | Wirkung |
| --- | --- |
| **Stunden bis Reupload** | Überschreibt die Wartezeit der Releasegruppe für diesen Hoster. |
| **Reuploadauslöser: Teilweise oder komplett offline** (Standard) | Die Wartezeit beginnt, sobald die erste Datei offline geht. |
| **Reuploadauslöser: Erst wenn komplett offline** | Wartet, bis alle Dateien offline sind. Kommt eine Datei wieder online, startet die Frist neu, sobald wieder alle Dateien offline sind. |
| **Immer alle Dateien neu hochladen** | Lädt auch Parts erneut hoch, die noch online sind. |

**Erst wenn komplett offline** vermeidet wiederholte Reuploads, wenn der Hoster einzelne Parts nach und nach löscht.
**Immer alle Dateien neu hochladen** setzt das Uploaddatum aller Parts zurück.

## 8. Manuelle Reuploads

Öffne das Release und gehe zu **Uploads > Verlauf**. Wähle beim betroffenen Upload
**Manuellen Reupload erstellen** im `...`-Menü.
Das geht bei `Offline`, `PartiallyOnline`, `Canceled` oder `Failed`.

Auch hier darf es keinen [blockierenden Ersatzupload](#7-automatische-reuploads) geben.

## 9. Linkcryptercontainer nach einem Reupload

Bearcat aktualisiert den bestehenden Container für dieselbe Uploadkonfiguration und Linkcrypterkonfiguration.
Das gilt auch für Container von Releasecollections und für **Release (alle Hoster als Mirrors)**.
Bei gemeinsamen Containern ersetzt der Reupload den Mirror seiner Uploadkonfiguration.
Gelingt das, bleibt die URL gleich und die Links in deinen Posts bleiben gültig.

Schlägt die Aktualisierung fehl, behält der Container seine URL und bekommt den Status `Aktualisierung fehlgeschlagen`.
Bearcat versucht die Aktualisierung nach 15 Minuten erneut. Bis dahin enthält der Container noch die alten Links.

Meldet der Anbieter, dass der Container nicht mehr existiert, erstellt Bearcat einen neuen Container mit
neuer URL und schickt eine Benachrichtigung. Das Release oder die Releasecollection kommt zurück in die [Postwarteschlange](/de/post-queue/),
damit bestehende Posts mit der neuen URL aktualisiert werden können.

Du kannst einen Container auch manuell aktualisieren oder neu erstellen:

- **Jetzt aktualisieren** (`Erstellt` oder `Aktualisierung fehlgeschlagen`): aktualisiert den Container sofort
  mit den aktuellen Links und Einstellungen. Die Wartezeit entfällt. Dabei prüft Bearcat auch, ob der Container
  noch existiert, und erstellt ihn bei Bedarf neu.
- **Neu erstellen** (nur `Aktualisierung fehlgeschlagen`): erstellt einen neuen Container mit neuer URL und
  legt das Release oder die Releasecollection wieder in die Postwarteschlange. Der alte Container bleibt beim
  Linkcrypter bestehen. Schlägt die Erstellung fehl, verwendet Bearcat weiterhin den alten Container und seine URL.

## 10. Aufräumen nach erfolgreichem Upload

Unter [Automatisches Aufräumen](/de/advanced-configuration/#automatisches-aufräumen) kannst du
Managed Releases nach einer Frist in Unmanaged umwandeln und optional den Releaseordner löschen lassen.
Lokale Archive kannst du behalten, löschen oder in einen [Speicherordner](/de/archive-storage-folders/) verschieben lassen.
Standardmässig sind beide Aufräumregeln ausgeschaltet.

Fehlen Archive beim nächsten Reupload, stellt Bearcat sie von einem [Mirror](/de/mirror-downloads/)
wieder her oder packt sie bei Managed Releases neu. Das Aufräumen löscht keine Dateien auf dem Hoster.

## Archivwiederverwendung und Repackaging

Hoster erkennen Dateien oft an ihrem MD5-Hash. Wurde ein Archiv bereits zum gleichen Hostertyp hochgeladen,
braucht Bearcat neue Hashes, bevor es das Archiv erneut hochlädt.

Neue Hashes brauchen nur Dateien, die erneut hochgeladen werden. Die übrigen Parts behalten ihren Hash.

- **RAR:** Bearcat hängt Nullbytes an, bis jede hochzuladende Datei einen Hash hat, der für diese
  Archivkonfiguration noch nicht verwendet wurde. Das Archiv lässt sich weiterhin normal entpacken.
  Bearcat behält die Hashhistorie auch dann, wenn die lokalen Dateien gelöscht wurden.
- **7-Zip:** Die Parts lassen sich so nicht ändern, ohne das Archiv zu beschädigen. Bearcat
  erstellt deshalb ein neues Archiv. Müssen keine Dateien erneut hochgeladen werden, kann es das Archiv wiederverwenden.

Bevor Bearcat ein wiederverwendetes Archiv ändert, prüft es, ob ein anderer aktiver Upload es verwendet.
Falls ja, wartet es auf einen späteren Durchlauf. Fehlt eine hochzuladende Datei lokal, stellt Bearcat
sie zuerst von einem [Mirrorhoster](/de/mirror-downloads/) wieder her und ändert danach die Hashes.
Liegt das Archiv in einem Speicherordner mit aktivierter Option **Lokale Arbeitskopie für Reuploads**, ändert
Bearcat die Hashes der lokalen Arbeitskopie. Sonst ändert es sie im Speicherordner.

### Die Noncedatei und Repackaging

**Noncedatei erstellen** fügt neu gepackten Archiven eine zufällige `__nonce.txt` hinzu.
Bearcat entfernt sie nach dem Packen aus dem Releaseordner, auch bei einem Fehler.

RAR bekommt neue Hashes durch angehängte Nullbytes, mit oder ohne Noncedatei.
Diese Bytes zählen zum Dateigrössenlimit des Hosters.

7-Zip muss die Dateien mit geänderter Nonce, Kompression oder grösseren Parts neu packen.
Unter [Archivrepackaging](/de/advanced-configuration/#archivrepackaging) findest du die Strategien
und die Ausnahme für ältere RAR-Archive mit fehlenden Hashes.
