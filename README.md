<p align="center">
  <img src="assets/logo.svg" alt="JellySignup" width="120">
</p>

<h1 align="center">JellySignup</h1>

<p align="center">
  Selbstregistrierung für Jellyfin: mit Einladungscode, Admin-Genehmigung und fertiger Einrichtung in Seerr.
</p>

<p align="center">
  <a href="https://github.com/dominikramachers/jellyfin-plugin-jellysignup/actions/workflows/build.yml"><img src="https://github.com/dominikramachers/jellyfin-plugin-jellysignup/actions/workflows/build.yml/badge.svg" alt="Build"></a>
  <img src="https://img.shields.io/badge/Jellyfin-12.x-00a4dc" alt="Jellyfin 12.x">
  <img src="https://img.shields.io/badge/.NET-10-512bd4" alt=".NET 10">
</p>

---

## Funktionen

- **"Konto erstellen"** auf der Anmeldeseite. Benutzername, E-Mail und Passwort legt die Person selbst fest.
- **Schönere Anmeldeseite:** Glas-Karte mit deinem Splashscreen als Hintergrund und dem Logo aus Jellyfin Enhanced (falls dort eines hochgeladen ist). Abschaltbar unter *Einstellungen → Allgemein*.
- **Sieht aus wie deine Anmeldeseite:** Registrierung, Bestätigung und Passwort-Reset übernehmen automatisch das aktive Theme (Theme-Plugins, eigenes CSS).
- **Nichts ohne dich:** Einladungscode, Bestätigung der E-Mail-Adresse, dann deine Genehmigung. Vorher gibt es kein Konto.
- **Rechte-Profile:** Rechte eines Vorlage-Nutzers, Seerr-Rechte und Kontingente, Eintrag im Zahlungsstatus.
- **Seerr:** Nutzer anlegen, E-Mail setzen, Benachrichtigungen zu Anfragen einschalten.
- **Benachrichtigung der Admins:** Zahl-Badge, Popup, Aktivitätsprotokoll, wahlweise Push (Webhook) und E-Mail.
- **Passwort vergessen** per E-Mail, für Jellyfin und damit auch für Seerr.

Die Nutzerverwaltung bleibt in Jellyfin. Das Plugin zeigt unter **Dashboard → Registrierung** nur Anfragen und Einstellungen.

## Ablauf

```mermaid
flowchart LR
    A[Konto erstellen] --> B[E-Mail bestätigen]
    B --> C{Admin prüft}
    C -- Ablehnen --> D[Nachricht mit Grund]
    C -- Genehmigen --> E[Jellyfin-Konto]
    E --> F[Seerr] --> G[Zahlungsstatus] --> H[Willkommensmail]
```

## Voraussetzungen

| | Wofür |
|---|---|
| Jellyfin 12.x | Pflicht |
| SMTP-Postfach | Pflicht: Bestätigung, Willkommensmail, Passwort-Reset |
| HTTPS-Adresse | Pflicht: steht in allen Links |
| Plugin [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation) | optional: Zahl-Badge, und "Konto erstellen" öffnet im selben Tab statt in einem neuen |
| [Seerr](https://github.com/seerr-team/seerr) | optional |
| Plugin [Payment Tracker](https://github.com/dominikramachers/jellyfin-plugin-payment-tracker) | optional, für den Zahlungsstatus |

## Installation

1. Jellyfin sichern (Dashboard → Sicherungen).
2. Dashboard → Plugins → Repositories, hinzufügen:
   ```
   https://raw.githubusercontent.com/dominikramachers/jellyfin-plugin-jellysignup/main/manifest.json
   ```
3. **JellySignup** installieren und Jellyfin neu starten.

## Einrichtung

1. **Proxy eintragen.** Steht Jellyfin hinter nginx o. Ä., unter *Netzwerk → Bekannte Proxys* dessen Adresse eintragen. Sonst sieht Jellyfin alle Besucher mit derselben Adresse und die Limits greifen für alle gemeinsam.
2. **Registrierung → Einstellungen:** öffentliche Adresse, Seerr-Adresse und API-Schlüssel.
3. **SMTP** eintragen oder mit *Aus Seerr übernehmen* holen, dann Testmail senden.
4. **Passwort-Test** unter *Diagnose* ausführen.
5. **Profil anlegen.** Vorher in Jellyfin einen Vorlage-Nutzer erstellen, Bibliotheken und Limits setzen und ihn deaktivieren.
6. **Code erstellen** und den Link weitergeben.
7. Erst dann **Registrierung aktiv** einschalten.

### Push über Home Assistant

Das Plugin schickt `{"title": "…", "message": "…", "open": 1}` per POST an die Webhook-Adresse. Beispiel-Automation (eigene, lange und zufällige `webhook_id` wählen):

```yaml
alias: Push bei neuer Registrierung
triggers:
  - trigger: webhook
    webhook_id: HIER-ETWAS-LANGES-ZUFAELLIGES
    allowed_methods: [POST]
    local_only: false
actions:
  - action: notify.send_message
    target:
      entity_id: notify.dein_handy
    data:
      title: "{{ trigger.json.title }}"
      message: "{{ trigger.json.message }}"
```

Webhook-Adresse im Plugin: `https://<dein-home-assistant>/api/webhook/<webhook_id>`

## Sicherheit

- Ohne Anmeldung erreichbar sind nur die drei Formulare mit ihren Schnittstellen und das Logo der Anmeldeseite (fester Dateipfad).
- Passwörter werden sofort mit Jellyfins Verfahren gehasht; der Hash wird nach der Entscheidung gelöscht.
- Codes und Links sind zufällig, nur als Hash gespeichert, befristet und begrenzt nutzbar.
- Limits je Besucheradresse (IPv6 je /64-Netz), höchstens ein Reset-Link je Konto in 5 Minuten.
- Keine Auskunft darüber, ob zu einer Adresse oder einem Namen ein Passwort-Reset möglich ist.
- Genehmigte Konten bekommen nie Admin- oder Löschrechte. Kein Passwort-Reset für Admins.
- SMTP-Passwort, Seerr-Schlüssel und Webhook liegen in einer nur für den Dienst lesbaren Datei und werden nie angezeigt.
- Unbestätigte Anfragen verschwinden nach 24 Stunden, abgelehnte nach 30 Tagen.

## Grenzen

- TV-Apps und manche Handy-Apps zeigen den Button nicht. Dort hilft der Einladungslink im Browser.
- Wer einen gültigen Einladungscode hat, erfährt, ob ein Benutzername schon vergeben ist.
- Zahlungsstatus wird von der Admin-Seite angelegt, also nur, wenn dort genehmigt wird.
- Vor dem Deinstallieren *Registrierung aktiv*, *Passwort vergessen* und das Design der Anmeldeseite ausschalten, damit Button, Link und Gestaltung verschwinden.

## Entwicklung

- **Build** läuft bei jedem Push.
- **Test** (`tools/test/run.sh`, Workflow-Vorlage in `docs/test.yml`): startet ein Wegwerf-Jellyfin mit SleekFin, Seerr und Testpostfach und spielt den ganzen Ablauf durch. Das Ergebnis liegt im Zweig `testresults`.
- **Release:** Actions → Release → Run workflow. Version leer lassen zählt hoch. Änderungen vorher im `CHANGELOG.md` unter "Unreleased" eintragen.
