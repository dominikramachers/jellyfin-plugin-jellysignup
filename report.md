# Testlauf
Testserver mit SleekFin 1.9.0.0
Testserver mit File Transformation 3.0.3.0
Testserver mit Payment Tracker 1.2.2.0
Jellyfin-Image: 12.4

## Einrichtung

- ✅ Plugin JellySignup geladen — Status Active
- ✅ Plugin SleekFin geladen — Status Active
- ✅ Plugin File Transformation geladen — Status Active
- ✅ Plugin Payment Tracker geladen — Status Active
- ✅ Seerr eingerichtet samt SMTP — HTTP 200

## Einstellungen

- ✅ Adresse ohne https wird abgelehnt
- ✅ Speichern — Gespeichert.
- ✅ Geheimnisse werden nie zurückgegeben
- ✅ SMTP aus Seerr übernehmen — SMTP-Daten aus Seerr übernommen.
- ✅ Passwort-Test — Bestanden: Anmeldung mit dem vorab erzeugten Hash funktioniert.
- ✅ Testmail — Testmail verschickt.
- ✅ Test-Push — Test-Push verschickt.
- ✅ Test-Mail an Admins — Testmail an die Admins verschickt.
- ✅ Button "Konto erstellen" auf der Anmeldeseite eingetragen
- ✅ "Passwort vergessen?" eingetragen, Jellyfins Knopf ausgeblendet
- ✅ Skript in die Weboberfläche eingetragen
- ✅ Profil angelegt — Profil gespeichert.
- ✅ Admin-Recht in Seerr wird aus dem Profil entfernt — Rechte 160
- ✅ Einladungscode erstellt

## Sicherheit ohne Anmeldung

- ✅ Admin/Requests ohne Anmeldung gesperrt — HTTP 401
- ✅ Admin/Settings ohne Anmeldung gesperrt — HTTP 401
- ✅ Admin/Invites ohne Anmeldung gesperrt — HTTP 401
- ✅ Admin/Profiles ohne Anmeldung gesperrt — HTTP 401
- ✅ Admin/Users ohne Anmeldung gesperrt — HTTP 401
- ✅ Admin/Count ohne Anmeldung gesperrt — HTTP 401
- ✅ Sicherheits-Header gesetzt
- ✅ Falsche Codes werden nach 5 Versuchen gebremst — 400,400,400,400,400,429
- ✅ Sperre gilt nur für diese Adresse
- ✅ Kurzes Passwort abgelehnt
- ✅ Ungültige E-Mail abgelehnt
- ✅ Vorhandener Benutzername abgelehnt
- ✅ Kein Übergriff auf Pfade im Namen

## Theme (SleekFin und eigenes CSS)

- ✅ Desktop: Stile der Anmeldeseite geladen
- ✅ Desktop: Eingabefeld sieht aus wie auf der Anmeldeseite
- ✅ Desktop: Knopf sieht aus wie auf der Anmeldeseite
- ✅ Desktop: Beschriftung sieht aus wie auf der Anmeldeseite
- ✅ Desktop: Seite sieht aus wie auf der Anmeldeseite
- ✅ Desktop: Hintergrund sieht aus wie auf der Anmeldeseite
- ✅ Desktop: nichts ragt seitlich heraus — 1280 von 1280 px
- ✅ Desktop: Kopfzeile verdeckt die Überschrift nicht — Überschrift ab 103, Kopfzeile bis 0
- ✅ Desktop: Felder breit genug und mittig — Feld 453–827
- ✅ Desktop: Seite sichtbar — layout-desktop sleekfin-main-ui sleekfin-menu-ui sleekfin-media-mounted sleekfin-header-loading
- ✅ Desktop: Knopf erreichbar
- ✅ Handy: Stile der Anmeldeseite geladen
- ✅ Handy: Eingabefeld sieht aus wie auf der Anmeldeseite
- ✅ Handy: Knopf sieht aus wie auf der Anmeldeseite
- ✅ Handy: Beschriftung sieht aus wie auf der Anmeldeseite
- ✅ Handy: Seite sieht aus wie auf der Anmeldeseite
- ✅ Handy: Hintergrund sieht aus wie auf der Anmeldeseite
- ✅ Handy: nichts ragt seitlich heraus — 390 von 390 px
- ✅ Handy: Kopfzeile verdeckt die Überschrift nicht — Überschrift ab 97, Kopfzeile bis 0
- ✅ Handy: Felder breit genug und mittig — Feld 35–355
- ✅ Handy: Seite sichtbar — layout-desktop sleekfin-main-ui sleekfin-menu-ui sleekfin-media-mounted sleekfin-header-loading
- ✅ Handy: Knopf erreichbar
- ✅ "Konto erstellen" sieht aus wie ein Knopf — rgb(40, 112, 234), 374 px, raised button-submit emby-button button-link
- ✅ Button öffnet die Registrierung im selben Tab

## Registrierung und Bestätigung

- ✅ Code aus dem Link übernommen und aus der Adresszeile entfernt
- ✅ Formular abgeschickt
- ✅ Bestätigungsmail mit Link auf die eingestellte Adresse
- ✅ Bestätigungsmail ohne Passwort und Benutzereingaben
- ✅ Vor der Genehmigung keine Anmeldung
- ✅ Unbestätigte Anfrage meldet nichts
- ✅ E-Mail bestätigt
- ✅ Bestätigungslink nur einmal nutzbar — HTTP 400
- ✅ Passwort nirgends im Klartext gespeichert
- ✅ Datendateien nur für den Dienst lesbar

## Benachrichtigung der Admins

- ✅ Push über Webhook — {"title":"Testserver: Registrierung","message":"Neue Anfrage von Max Mustermann. Pr\u00FCfen im Dashboard unter Registrierung.","open":1}
- ✅ E-Mail an die Admins
- ✅ Eintrag im Aktivitätsprotokoll
- ✅ Zweite Anfrage innerhalb von 10 Minuten löst keinen weiteren Push aus — 1 Meldung(en)

## Genehmigen im Admin-Reiter

- ✅ Popup beim angemeldeten Admin
- ✅ Zahl-Badge sichtbar
- ✅ Eingaben erscheinen nur als Text (kein Skript ausgeführt)
- ✅ Profil des Codes vorausgewählt
- ✅ Genehmigen — Konto für Max Mustermann angelegt.
- ✅ Schritt Jellyfin erledigt
- ✅ Schritt Seerr erledigt
- ✅ Schritt Zahlungsstatus erledigt
- ✅ Schritt Mail erledigt
- ✅ Ablehnen
- ✅ Ablehnungsmail mit Begründung

## Ergebnis in Jellyfin, Seerr und Zahlungsstatus

- ✅ Anmeldung mit dem bei der Registrierung gewählten Passwort — HTTP 200
- ✅ Keine Admin-Rechte, nicht gesperrt
- ✅ Rechte vom Vorlage-Nutzer übernommen
- ✅ Normaler Nutzer kommt nicht an die Admin-Schnittstelle — HTTP 403
- ✅ Passwort-Hash nach der Entscheidung gelöscht
- ✅ In Seerr angelegt
- ✅ E-Mail in Seerr gesetzt — max@test.local
- ✅ Seerr-Rechte laut Profil — Rechte 160
- ✅ E-Mail-Benachrichtigungen gesetzt — {"email":76,"discord":0,"pushbullet":0,"pushover":0,"slack":0,"telegram":0,"webhook":0,"webpush":8190}
- ✅ Sprache Deutsch — de
- ✅ Im Zahlungsstatus angelegt
- ✅ Willkommensmail mit Adressen
- ✅ Willkommensmail ohne Passwort

## Passwort vergessen

- ✅ Unbekannt und Admin bekommen dieselbe Antwort, aber keine Mail
- ✅ Reset-Link auf die eingestellte Adresse
- ✅ Altes Passwort gilt nicht mehr
- ✅ Neues Passwort gilt
- ✅ Alte Sitzungen abgemeldet
- ✅ Reset-Link nur einmal nutzbar — HTTP 400
- ✅ Reset auch über den Benutzernamen

## Grenzen und Abschalten

- ✅ Widerrufener Code abgelehnt
- ✅ Code mit einer Nutzung nimmt nur eine Anfrage — 200, 400
- ✅ Abschalten entfernt Button und Link, eigener Text bleibt
- ✅ Eigenes CSS bleibt, Ausblenden entfernt
- ✅ Registrierung abgeschaltet

**Alle Prüfungen bestanden.**

## Zusammenspiel und Grenzen

- ✅ Skripte von JellySignup und Zahlungsstatus stehen nebeneinander
- ✅ Reset für die Prüfung wieder eingeschaltet — Gespeichert.
- ✅ Reset über den Benutzernamen hat wirklich eine zweite Mail verschickt — 2 Mail(s)
- ✅ Höchstens ein Reset-Link je Konto in 5 Minuten — HTTP 200, 2 Mail(s)

## Favicon

- ✅ Ohne eigenes Favicon kommt das von Jellyfin — HTTP 200, 6830 Bytes
- ✅ Favicon aus Jellyfin Enhanced wird ausgeliefert — HTTP 200
- ✅ Seite Signup bindet das Favicon ein
- ✅ Seite Confirm bindet das Favicon ein
- ✅ Seite Reset bindet das Favicon ein

## Anmeldeseite

- ✅ Ohne hochgeladenes Logo liefert /Logo nichts
- ✅ Logo aus Jellyfin Enhanced wird ausgeliefert — HTTP 200
- ✅ Desktop: Anmeldung als Karte — Ecken 22px, Karte 440 px, Seite 1280 von 1280 px
- ✅ Desktop: Logo in der Karte — url("http://127.0.0.1:8096/JellySignup/Logo?v=639339927042853247")
- ✅ Desktop: "Passwort vergessen" genau einmal — 1-mal sichtbar
- ✅ Desktop: "Konto erstellen" so breit wie "Einloggen" — 374 / 374 px
- ✅ Desktop: Quick Connect so breit wie "Einloggen" — 374 / 374 px
- ✅ Desktop: Felder der Anmeldung 44 px hoch — 44, 44 px
- ✅ Desktop: Felder der Registrierung 44 px hoch — 44, 44, 44, 44, 44, 44 px
- ✅ Desktop: Nachrichtenfeld mehrzeilig — 132 px hoch
- ✅ Handy: Anmeldung als Karte — Ecken 22px, Karte 358 px, Seite 390 von 390 px
- ✅ Handy: Logo in der Karte — url("http://127.0.0.1:8096/JellySignup/Logo?v=639339927042853247")
- ✅ Handy: "Passwort vergessen" genau einmal — 1-mal sichtbar
- ✅ Handy: "Konto erstellen" so breit wie "Einloggen" — 320 / 320 px
- ✅ Handy: Quick Connect so breit wie "Einloggen" — 320 / 320 px
- ✅ Handy: Felder der Anmeldung 44 px hoch — 44, 44 px
- ✅ Handy: Felder der Registrierung 44 px hoch — 44, 44, 44, 44, 44, 44 px
- ✅ Handy: Nachrichtenfeld mehrzeilig — 132 px hoch
- ✅ Design abschaltbar, Ausblenden bleibt
- ✅ Design wieder an

## Admin-Seite

- ✅ Reiter Einladungen zeigt den Code
- ✅ Auswahlfeld #iProfile einzeilig — 32 px hoch
- ✅ Profilformular anfangs zu
- ✅ Bearbeiten öffnet das Formular mit Werten
- ✅ Auswahlfeld #pTemplate einzeilig — 32 px hoch
- ✅ Neues Profil: Formular leer, Beitragsfelder zu
- ✅ Abschnitte anfangs zugeklappt bis auf Allgemein
- ✅ Schalter für das Design ist an
- ✅ Abschnitt E-Mail lässt sich aufklappen
- ✅ Auswahlfeld #sSecurity einzeilig — 32 px hoch
- ✅ Keine Skriptfehler auf der Admin-Seite

**Ergänzende Prüfungen: alle bestanden.**

## Kopfleiste

- ✅ Desktop: Anmeldeseite ohne Kopfleiste — 0 Leiste(n), Seite ab 0 px 
- ✅ Desktop: nach dem Anmelden ist die Kopfleiste da — 1 Leiste(n) auf #/home
- ✅ Desktop: auch im Dashboard — 1 Leiste(n)
- ✅ Handy: Anmeldeseite ohne Kopfleiste — 0 Leiste(n), Seite ab 0 px 
- ✅ Handy: nach dem Anmelden ist die Kopfleiste da — 1 Leiste(n) auf #/home
- ✅ Handy: auch im Dashboard — 1 Leiste(n)
- ✅ Flaches Fenster: Anmeldeseite ohne Kopfleiste — 0 Leiste(n), Seite ab 0 px 
- ✅ Flaches Fenster: nach dem Anmelden ist die Kopfleiste da — 1 Leiste(n) auf #/home
- ✅ Flaches Fenster: auch im Dashboard — 1 Leiste(n)

**Kopfleiste: alle bestanden.**

Exit-Code: 0
