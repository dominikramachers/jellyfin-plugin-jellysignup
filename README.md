# JellySignup

Jellyfin-Plugin (ab 12.0) für die Selbstregistrierung mit Einladungscode und Admin-Genehmigung. Die Nutzerverwaltung bleibt in Jellyfin; das Plugin zeigt unter **Registrierung** nur Anfragen und Einstellungen.

## Stand: Etappe 1 (noch nicht gebaut oder getestet)

- Einladungscodes, Registrierungsformular, E-Mail-Bestätigung
- Button "Konto erstellen" über den Login-Disclaimer
- Admin-Seite mit Anfragen und Einstellungen, SMTP-Übernahme aus Seerr
- Passwort-Test (prüft, ob ein vorab erzeugter Hash zur Anmeldung taugt)

Genehmigen, Benachrichtigungen, Seerr-Einrichtung und Passwort-Reset folgen.

## Bauen

`docs/build.yml` nach `.github/workflows/build.yml` kopieren.

## Hinweis

Vor dem Deinstallieren die Registrierung in den Einstellungen abschalten, damit der Button von der Anmeldeseite verschwindet.
