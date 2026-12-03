---
title: "Massenaktionen für Releases"
description: "Mehrere Releases oder Releasecollections auf einmal ändern, Linkcrypter oder Bildhoster hinzufügen oder sie wieder in die Postwarteschlange stellen."
---

Öffne **Releases** und setze die Häkchen bei den Releases, die du bearbeiten willst. Unten auf der Seite erscheint
eine Leiste mit den Massenaktionen.

## Alle Treffer auswählen

Mit **Alle auf der Seite auswählen** markierst du alle Releases der aktuellen Seite. Hat deine Suche mehr Treffer,
als auf eine Seite passen, erscheint danach zum Beispiel **Alle 120 Treffer auswählen**. Ein Klick darauf wählt
alle Treffer deiner aktuellen Suche über sämtliche Seiten aus. Ohne aktiven Filter sind das alle Releases.

![bulk-actions-select-all-hits.png](../images/bulk-actions-select-all-hits.png)

Solange diese Auswahl aktiv ist, zeigt die Leiste etwa **Alle 120 Treffer** an. Wenn du die Suche änderst, ein
einzelnes Release abwählst oder auf **Auswahl aufheben** klickst, wird diese Auswahl aufgehoben. Beim Blättern auf
eine andere Seite bleibt sie bestehen.

Sind alle Treffer ausgewählt, stehen nur noch **Linkcrypter hinzufügen** und **Bildhoster hinzufügen** (unter
**Ändern**) sowie **Postwarteschlange** zur Verfügung.

![bulk-actions-all-hits-selected.png](../images/bulk-actions-all-hits-selected.png)

## Ändern

Über **Ändern** kannst du die ausgewählten Releases anpassen:

- **Releasegruppe**: verschiebt die Releases in eine andere Releasegruppe.
- **Primärsprache**: setzt die Primärsprache der Releases.
- **Linkcrypter hinzufügen**: fügt den Releases einen zusätzlichen Linkcrypter hinzu (siehe
  [Linkcrypter hinzufügen](#linkcrypter-hinzufügen)).
- **Bildhoster hinzufügen**: fügt den Releases einen zusätzlichen Bildhoster hinzu (siehe
  [Bildhoster hinzufügen](#bildhoster-hinzufügen)).

![bulk-actions-change-menu.png](../images/bulk-actions-change-menu.png)

Bei **Releasegruppe** und **Primärsprache** wählst du im nächsten Schritt direkt den neuen Wert aus.

## Linkcrypter hinzufügen

Hier fügst du den Uploadkonfigurationen der ausgewählten Releases einen Linkcrypter hinzu, zum Beispiel nachdem du
einen neuen Crypter registriert hast. Wähle den Linkcrypter, stelle unter **Container erstellen für** entweder
**Jedes Release einzeln** oder **Release (alle Hoster als Mirrors)** ein und lege Passwort sowie Optionen fest.

![bulk-actions-add-link-crypter.png](../images/bulk-actions-add-link-crypter.png)

Zusätzlich gibt es zwei optionale Einstellungen:

- **Nur Uploadkonfigurationen des Hosters**: beschränkt die Änderung auf einen einzelnen Hoster inklusive seiner
  Accountpools.
- **Betroffene Releases wieder in die Postwarteschlange stellen**: stellt alle Releases, die den Linkcrypter
  erhalten haben, wieder in die Warteschlange. Dabei gelten dieselben Regeln wie unter
  [Postwarteschlange](#postwarteschlange).

Releasetemplates werden dabei nicht geändert. Füge den Linkcrypter dort von Hand hinzu, damit ihn auch künftige
Releases bekommen.

Die Vorschau zeigt dir vorab, wie viele Releases und Uploadkonfigurationen angepasst werden und was übersprungen
wird:

- Videouploads und Uploadslots von Collections.
- Uploadkonfigurationen, die diesen Linkcrypter bereits mit **Jedes Release einzeln** oder **Release (alle Hoster
  als Mirrors)** nutzen. Ein Linkcrypter, der nur für **Die ganze Releasecollection** aktiv ist, zählt dabei nicht.
- Bei **Release (alle Hoster als Mirrors)**: Releases, die diesen Linkcrypter für alle Hoster bereits mit anderen
  Einstellungen verwenden. Ein gemeinsamer Container braucht für alle Hoster dieselben Einstellungen.

Für bereits abgeschlossene Uploads erstellt Bearcat die Container automatisch im Hintergrund (siehe
[Linkcryptercontainer](/de/upload-lifecycle/#5-linkcryptercontainer)). Bei **Jedes Release einzeln** bekommen nur
Uploads einen Container, die online sind.

## Bildhoster hinzufügen

Hier fügst du den ausgewählten Releases eine
[Bilduploadkonfiguration](/de/account-settings/#bilduploadkonfiguration) hinzu, zum Beispiel nachdem du einen neuen
Bildhoster registriert hast. Wähle die Bildhosterregistrierung, vergib bei Bedarf einen Namen und lege fest, welche
Bilder hochgeladen werden sollen. Lässt du den Namen leer, verwendet Bearcat den Namen der Registrierung.

![bulk-actions-add-image-hoster.png](../images/bulk-actions-add-image-hoster.png)

Aktiviere **Betroffene Releases wieder in die Postwarteschlange stellen**, wenn die angepassten Releases wieder in
der Postwarteschlange erscheinen sollen (nach denselben Regeln wie unter [Postwarteschlange](#postwarteschlange)).

Releasetemplates werden dabei nicht geändert. Füge den Bildhoster dort von Hand hinzu, damit ihn auch künftige
Releases bekommen.

Die Vorschau zeigt dir vorab, wie viele Releases angepasst und wie viele übersprungen werden. Releases, die bereits
eine Bilduploadkonfiguration für diese Registrierung haben, werden übersprungen. Bilduploadkonfigurationen von
Releasecollections zählen dabei nicht.

Bearcat lädt die gewählten Bilder automatisch im Hintergrund hoch: das Cover (falls die Metadaten des Releases eines
enthalten) sowie vorhandene Screenshots und das Screenshotraster. Sind für das Release Screenshots aktiviert, aber
noch nicht vorhanden, erstellt Bearcat sie zuerst.

## Postwarteschlange

Mit **Postwarteschlange** holst du Releases, die schon als gepostet markiert waren, zurück in die
[Postwarteschlange](/de/post-queue/). Der Dialog zeigt dir vorab, wie viele Releases wieder in der Warteschlange
landen und wie viele übersprungen werden:

- **Nie als gepostet markiert**: Das Release war noch nie als gepostet markiert, es gibt also nichts zurückzusetzen.
- **Kein abgeschlossener Upload**: Das Release hat ausserhalb von Collectionslots keinen abgeschlossenen Upload auf
  einem aktiven Konto und würde deshalb gar nicht in der Warteschlange erscheinen.

![bulk-actions-post-queue.png](../images/bulk-actions-post-queue.png)

Ein Release erscheint in der Warteschlange erst, wenn alle ausstehenden Bilduploads und Linkcryptercontainer fertig
sind (siehe auch [Wann etwas in die Warteschlange kommt](/de/post-queue/#wann-etwas-in-die-warteschlange-kommt)).

## Releasecollections

Öffne **Releasecollections** und setze die Häkchen bei den Collections, die du bearbeiten willst. Die Leiste unten
funktioniert bei der Auswahl genauso wie bei den Releases, inklusive der Auswahl aller Suchtreffer. Solange alle
Treffer ausgewählt sind, steht **Löschen** nicht zur Verfügung.

![bulk-actions-release-collections.png](../images/bulk-actions-release-collections.png)

### Linkcrypter hinzufügen

Über **Ändern > Linkcrypter hinzufügen** fügst du allen Uploadslots der ausgewählten Collections einen Linkcrypter
mit Passwort und Optionen hinzu. Die Einstellung **Container erstellen für** gibt es hier nicht, denn Bearcat
erstellt immer einen Container pro Uploadslot.

Mit **Nur Uploadslots mit Hoster** beschränkst du die Änderung auf Slots, in denen mindestens eine
Uploadkonfiguration diesen Hoster oder einen seiner Accountpools nutzt. Uploadslots, die diesen Linkcrypter
bereits verwenden, werden komplett übersprungen. Einzelne Videouploads innerhalb eines Slots überspringt Bearcat
ebenfalls.

Releases, die später zur Collection hinzukommen, erhalten den Linkcrypter automatisch über ihren Uploadslot. Die
Container für bereits abgeschlossene Uploads erstellt Bearcat im Hintergrund.

### Bildhoster hinzufügen

Über **Ändern > Bildhoster hinzufügen** fügst du den ausgewählten Collections eine Bilduploadkonfiguration für das
Cover hinzu. Bearcat lädt das Cover automatisch im Hintergrund hoch.

Collections, die bereits eine Bilduploadkonfiguration für diese Registrierung haben, werden übersprungen.
Bilduploadkonfigurationen der einzelnen Releases in der Collection zählen dabei nicht. Releasetemplates werden
nicht geändert: Füge den Bildhoster dort bei den Bilduploadkonfigurationen für Releasecollections von Hand hinzu,
damit ihn auch künftige Collections bekommen.

### Postwarteschlange

Mit **Postwarteschlange** holst du Collections, die schon als gepostet markiert waren, zurück in die
[Postwarteschlange](/de/post-queue/). Collections, die nie als gepostet markiert waren oder in keinem Uploadslot
einen abgeschlossenen Upload auf einem aktiven Konto haben, werden übersprungen.

Auch beim Hinzufügen eines Linkcrypters oder Bildhosters kannst du die betroffenen Collections optional wieder in
die Postwarteschlange stellen. Dabei gelten dieselben Regeln.
