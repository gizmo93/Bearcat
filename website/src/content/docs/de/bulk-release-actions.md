---
title: "Massenaktionen für Releases"
description: "Viele Releases auf einmal ändern, erweitern oder wieder in die Postwarteschlange stellen."
---

Öffne **Releases** und setze die Häkchen bei den Releases, die du ändern willst. Unten auf der Seite erscheint
eine Leiste mit den Massenaktionen.

## Alle Treffer auswählen

**Alle auf der Seite auswählen** wählt alle Releases der aktuellen Seite aus. Sind alle ausgewählt und hat
die Suche mehr Treffer als eine Seite, zeigt die Leiste **Alle N Treffer auswählen**. Ein Klick wählt alle
Treffer der aktuellen Suche über alle Seiten aus. Ohne Filter sind das alle Releases.

Die Leiste zeigt dann **Alle N Treffer**. Eine geänderte Suche, das Umschalten eines einzelnen Releases oder
**Auswahl aufheben** beendet diesen Modus. Ein Seitenwechsel behält ihn bei.

Mit allen Treffern sind nur **Ändern** mit **Linkcrypter hinzufügen** und **Bildhoster hinzufügen** sowie
**Postwarteschlange** verfügbar.

## Ändern

**Ändern** öffnet eine durchsuchbare Liste:

- **Releasegruppe**: verschiebt die ausgewählten Releases in eine andere Releasegruppe.
- **Primärsprache**: setzt die Primärsprache der ausgewählten Releases.
- **Linkcrypter hinzufügen**: öffnet einen Dialog, siehe [Linkcrypter hinzufügen](#linkcrypter-hinzufügen).
  Auch mit allen Treffern verfügbar.
- **Bildhoster hinzufügen**: öffnet einen Dialog, siehe [Bildhoster hinzufügen](#bildhoster-hinzufügen).
  Auch mit allen Treffern verfügbar.

Bei Releasegruppe und Primärsprache wählst du danach den neuen Wert. Der Pfeil oben führt zurück zur Liste.

## Linkcrypter hinzufügen

Fügt den Uploadkonfigurationen der ausgewählten Releases einen Linkcrypter hinzu, zum Beispiel nach dem
Registrieren eines neuen Crypters. Wähle den Linkcrypter, **Container erstellen für** (**Jedes Release
einzeln** oder **Release (alle Hoster als Mirrors)**), das Passwort und die Optionen des Crypters. Optional:

- **Nur Uploadkonfigurationen des Hosters**: beschränkt die Änderung auf einen Hoster, inklusive seiner
  Accountpools.
- **Betroffene Releases wieder in die Postwarteschlange stellen**: stellt die Releases, die den Linkcrypter
  erhalten haben, nach den Regeln von [Postwarteschlange](#postwarteschlange) wieder in die Warteschlange.

Releasetemplates werden nicht geändert. Füge den Linkcrypter dort von Hand hinzu, damit neue Releases ihn
auch erhalten.

Die Vorschau zählt, was sich ändert. Übersprungen werden Videouploads, Uploadslots von Collections und
Uploadkonfigurationen, die diesen Linkcrypter bereits mit **Jedes Release einzeln** oder **Release (alle Hoster
als Mirrors)** haben. Ein Linkcrypter, der nur für **Die ganze Releasecollection** verwendet wird, zählt nicht. Bei **Release (alle Hoster
als Mirrors)** werden auch Releases übersprungen, die diesen Linkcrypter für alle Hoster
bereits mit anderen Einstellungen verwenden, weil alle Mitglieder dieses Containers dieselben Einstellungen
brauchen.

Die Container für bereits abgeschlossene Uploads entstehen im Hintergrund, wie unter
[Linkcryptercontainer](/de/upload-lifecycle/#5-linkcryptercontainer) beschrieben. Bei **Jedes Release einzeln**
erhalten nur Uploads, die online sind, einen Container.

## Bildhoster hinzufügen

Fügt den ausgewählten Releases eine [Bilduploadkonfiguration](/de/account-settings/#bilduploadkonfiguration)
hinzu, zum Beispiel nach dem Registrieren eines neuen Bildhosters. Wähle die Bildhosterregistrierung, einen
optionalen Namen und was hochgeladen wird. Ohne Namen wird der Name der Registrierung verwendet. Optional:

- **Betroffene Releases wieder in die Postwarteschlange stellen**: stellt die Releases, die den Bildhoster
  erhalten haben, nach den Regeln von [Postwarteschlange](#postwarteschlange) wieder in die Warteschlange.

Releasetemplates werden nicht geändert. Füge den Bildhoster dort von Hand hinzu, damit neue Releases ihn
auch erhalten.

Die Vorschau zählt, was sich ändert. Releases, die bereits eine Bilduploadkonfiguration mit dieser
Registrierung haben, werden übersprungen. Bilduploadkonfigurationen von Releasecollections zählen nicht.

Die Bilder werden automatisch im Hintergrund hochgeladen: das Cover, falls die Metadaten des Releases eines
haben, sowie vorhandene Screenshots und das Screenshotraster. Will das Release Screenshots und hat noch
keine, werden sie zuerst erstellt.

## Postwarteschlange

**Postwarteschlange** stellt Releases, die bereits als gepostet markiert sind, wieder in die
[Postwarteschlange](/de/post-queue/). Der Dialog zeigt, wie viele Releases sich ändern und wie viele
übersprungen werden:

- **Nie als gepostet markiert**: Es gibt nichts zurückzusetzen.
- **Kein abgeschlossener Upload**: Das Release hat ausserhalb von Collectionslots keinen abgeschlossenen
  Upload auf einem aktiven Konto und würde nie in der Warteschlange erscheinen.

Die Warteschlange wartet weiterhin auf Bilduploads und Linkcryptercontainer, wie unter
[Wann etwas in die Warteschlange kommt](/de/post-queue/#wann-etwas-in-die-warteschlange-kommt) beschrieben.
