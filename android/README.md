# Baudorf CRM für Android

Kleine Begleit-App zum CRM (crm.baudorf.de): Heute, Eingang, Kontakte, Objekte, Aufgaben, Notizen. Kotlin und Jetpack Compose, kein Play Store.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `daten/` | Anmeldung (Baudorf ID, OIDC mit PKCE), Schnittstelle `/api/app`, verschlüsselte Ablage der Sitzung |
| `hinweise/` | Benachrichtigungen empfangen, anzeigen, später erinnern |
| `ui/` | Ein Bildschirm oder Baustein je Datei, Farben und Schrift in `Design.kt` |

- Gegenstück im CRM: `src/Baudorf.Crm/Services/App/`. Rechte prüft immer der Server.
- Anmeldung: Client `crm-app` in `src/Baudorf.Auth/appsettings.json` (`MobileClients`), ohne Geheimnis. Rollen kommen vom Client `crm`.
- Auf dem Gerät liegt nur das Anmeldetoken, verschlüsselt mit einem Schlüssel aus dem Android Keystore. Kundendaten werden nicht gespeichert.
- Texte: `res/values` (Englisch) und `res/values-de` (Deutsch). Immer beide pflegen.

## Bauen

Braucht JDK 17 oder neuer und das Android SDK (`local.properties` mit `sdk.dir=...`).

```bash
./gradlew assembleDebug     # gegen https://localhost:7210 (Baudorf ID) und :7300 (CRM)
./gradlew assembleRelease   # gegen auth.baudorf.de und crm.baudorf.de
```

Signiert wird mit dem Schlüssel aus `~/Baudorf-App-Schluessel/keystore.properties` (`storeFile`, `storePassword`, `keyAlias`, `keyPassword`), anderer Ort über `-Pbaudorf.signatur=...`. Fehlt die Datei, bleibt die Release-Datei unsigniert. Geht der Schlüssel verloren, lassen sich installierte Apps nicht mehr aktualisieren, deshalb immer eine Sicherung aufbewahren. Vor jeder neuen Ausgabe `versionCode` erhöhen.

Signaturschlüssel, `keystore.properties` und `google-services.json` gehören nie ins Repository.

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
