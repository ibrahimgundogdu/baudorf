# Baudorf CRM für Android

Kleine Begleit-App zum CRM (crm.baudorf.de): Heute, Eingang, Kontakte, Objekte, Aufgaben, Notizen und Besuchsberichte von Property Care. Kotlin und Jetpack Compose, kein Play Store.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `daten/` | Freischaltung des Telefons, Anmeldung (Baudorf ID, OIDC mit PKCE), Schnittstelle `/api/app`, verschlüsselte Ablage, Besuchsberichte ohne Empfang (`Berichte.kt`), Aktualisierung der App |
| `hinweise/` | Benachrichtigungen empfangen, anzeigen, später erinnern |
| `ui/` | Ein Bildschirm oder Baustein je Datei, Farben und Schrift in `Design.kt` |

- Gegenstück im CRM: `src/Baudorf.Crm/Services/App/`. Rechte prüft immer der Server.
- Anmeldung: Client `crm-app` in `src/Baudorf.Auth/appsettings.json` (`MobileClients`), ohne Geheimnis. Rollen kommen vom Client `crm`.
- Auf dem Gerät liegen nur das Anmeldetoken und der Schlüssel des Telefons, verschlüsselt mit einem Schlüssel aus dem Android Keystore. Dazu kommen angefangene Besuchsberichte mit ihren Aufnahmen, im privaten Bereich der App: das Video bis es gesendet ist, der Rest bis der Bericht abgeschlossen ist. Sonst werden keine Kundendaten gespeichert.
- Texte: `res/values` (Englisch) und `res/values-de` (Deutsch). Immer beide pflegen.

## Bauen

Braucht JDK 17 oder neuer und das Android SDK (`local.properties` mit `sdk.dir=...`).

```bash
./gradlew assembleDebug     # gegen https://localhost:7210 (Baudorf ID) und :7300 (CRM)
./gradlew assembleRelease   # gegen auth.baudorf.de und crm.baudorf.de
```

Signiert wird mit dem Schlüssel aus `~/Baudorf-App-Schluessel/keystore.properties` (`storeFile`, `storePassword`, `keyAlias`, `keyPassword`), anderer Ort über `-Pbaudorf.signatur=...`. Fehlt die Datei, bleibt die Release-Datei unsigniert. Geht der Schlüssel verloren, lassen sich installierte Apps nicht mehr aktualisieren, deshalb immer eine Sicherung aufbewahren. Vor jeder neuen Ausgabe `versionCode` erhöhen.

Signaturschlüssel, `keystore.properties` und `google-services.json` gehören nie ins Repository.

## Telefon freischalten

- Ohne Code öffnet sich die App nicht. Den achtstelligen Code erstellt eine Person mit der Rolle Admin im CRM unter "App und Telefone". Er gilt 10 Minuten, für ein Telefon und eine Person.
- Danach schickt die App bei jedem Aufruf ihren Schlüssel (`X-Baudorf-Telefon`) und ihre Versionsnummer (`X-Baudorf-Version`) mit. Passt etwas nicht, antwortet das CRM mit 423 und `stand`: `code`, `gesperrt`, `person`, `abgemeldet` oder `update`.
- Apps bis 1.4 kennen das nicht. Sie funktionieren weiter, bis im CRM "Nur noch mit Code" gewählt ist. Das lässt sich nicht zurücknehmen.
- Auf dem Server: `tools/crm-migration/15_app_telefone.sql` ausführen.

## Besuchsberichte

- Nur mit der Rolle Admin und zweitem Faktor, wie die Seiten unter `/care` im CRM. Schnittstelle: `AppApi.Besuche.cs`.
- Starten und Veröffentlichen brauchen Internet. Dazwischen legt die App jede Eingabe und Aufnahme auf dem Telefon ab und sendet sie nach, sobald es geht (WorkManager). Videos warten auf Wunsch auf WLAN.
- Videos sind ohne Ton und höchstens eine Minute lang. Die App hat keine Berechtigung für das Mikrofon.
- Zuerst Baudorf.PropertyCare ausliefern (Migration `BerichtVideo`), danach das CRM.

## Fotos der Objekte

Die Bilder und, wenn im CRM keine Beschreibung steht, auch der Text kommen aus dem Inserat auf baudorf.de (`Objekt.InseratId`). Die App lädt sie direkt von dort, ohne Anmeldetoken, und hält bis zu 60 MB im Zwischenspeicher.

## Neue Version veröffentlichen

1. `versionCode` und `versionName` erhöhen, `./gradlew assembleRelease`, Signatur prüfen.
2. Angaben in eine JSON-Datei schreiben, in beiden Sprachen gleich viele Punkte: `{ "code": 6, "name": "1.5.0", "neuDe": ["..."], "neuEn": ["..."] }`
3. APK und JSON auf den Server kopieren und dort mit der Umgebung des Dienstes ausführen: `dotnet Baudorf.Crm.dll app-version <datei.apk> <angaben.json>`

Die Datei liegt danach im nicht öffentlichen R2-Speicher (`AppR2__...`, sonst der von Property Care mit dem Ordner `app-android`), lokal unter `src/Baudorf.Crm/storage/app-android`. Geladen wird sie über `crm.baudorf.de/app`. Die App bietet die Version beim nächsten Öffnen an, prüft die SHA-256-Summe und übergibt die Datei an Android. Android installiert nur Dateien mit derselben Signatur und fragt vorher.

## Benachrichtigungen

- Über Firebase Cloud Messaging, Projekt `baudorf-crm`. `google-services.json` aus der Firebase-Konsole nach `app/` legen. Ohne die Datei baut die App normal, Benachrichtigungen fehlen dann.
- Der Server schickt nur Art, Nummer und Uhrzeit, nie Namen oder Texte von Kunden. Den Text bildet die App (`hinweise/`).
- Jede Benachrichtigung steht 90 Tage in der Liste der App, je Person einmal, mit gelesen und ungelesen (`crm."AppHinweis"`). Namen liest der Server erst beim Öffnen der Liste nach, nach den Rechten der Person.
- Auf dem Server: `tools/crm-migration/13_app_push.sql` und `14_app_hinweise.sql` ausführen und `Push__ProjektId`, `Push__Konto`, `Push__Schluessel` setzen (Dienstkonto aus Firebase, der Schlüssel in einer Zeile ohne BEGIN und END). Ohne diese Werte bleibt der Versand aus.

## Lokal im Emulator testen

1. Baudorf ID und CRM mit dem Profil `https` starten.
2. Das Entwicklerzertifikat von .NET ist dem Emulator unbekannt. Deshalb eine eigene Test-CA erzeugen, einen kleinen TLS-Proxy davor setzen (8210 auf 7210, 8300 auf 7300) und die CA im Emulator als Nutzerzertifikat installieren. Nur die Debug-App vertraut solchen Zertifikaten.
3. `adb reverse tcp:7210 tcp:8210` und `adb reverse tcp:7300 tcp:8300`
4. Im Emulator eine Bildschirmsperre einrichten, sonst lässt die App nicht hinein.

Schrift: Inter, SIL Open Font License, siehe `licenses/Inter-OFL.txt`.
