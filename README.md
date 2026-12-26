# JellySignup

Jellyfin-Plugin (ab 12.0) für die Selbstregistrierung mit Einladungscode und Admin-Genehmigung. Die Nutzerverwaltung bleibt in Jellyfin; das Plugin zeigt unter **Registrierung** nur Anfragen und Einstellungen.

## Stand: Etappe 1 (baut, noch nicht getestet)

- Einladungscodes, Registrierungsformular, E-Mail-Bestätigung
- Button "Konto erstellen" über den Login-Disclaimer
- Admin-Seite mit Anfragen und Einstellungen, SMTP-Übernahme aus Seerr
- Passwort-Test (prüft, ob ein vorab erzeugter Hash zur Anmeldung taugt)

Genehmigen, Benachrichtigungen, Seerr-Einrichtung und Passwort-Reset folgen.

## Bauen und veröffentlichen

Die Workflows liegen als Vorlage in `docs/` und gehören nach `.github/workflows/`.

- **Build** läuft bei jedem Push.
- **Release**: Actions → Release → Run workflow. Version leer lassen zählt automatisch hoch. Änderungen vorher im `CHANGELOG.md` unter "Unreleased" eintragen.

Plugin-Katalog (Repository muss öffentlich sein):

```
https://raw.githubusercontent.com/dominikramachers/jellyfin-plugin-jellysignup/main/manifest.json
```

## Hinweis

Vor dem Deinstallieren die Registrierung in den Einstellungen abschalten, damit der Button von der Anmeldeseite verschwindet.
