// Ergänzende Prüfungen nach dem großen Ablauf (e2e.mjs); hängt an denselben Bericht an.
import { appendFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { chromium } from 'playwright';

const OUT = process.env.OUT;
const JF = 'http://127.0.0.1:8096';
const MAIL = 'http://127.0.0.1:8025';
const CLIENT = 'MediaBrowser Client="e2e", Device="e2e", DeviceId="e2e-extra", Version="1"';
const SETTINGS = {
  Enabled: false, ResetEnabled: true, PublicUrl: 'https://jellyfin.test.local', ServerDisplayName: 'Testserver',
  SmtpHost: '127.0.0.1', SmtpPort: 1025, SmtpSecurity: 'none', SmtpFrom: 'noreply@test.local', SmtpSenderName: 'Testserver', MaxOpenRequests: 25
};
// Ein Bildpunkt als Ersatz für ein in Jellyfin Enhanced hochgeladenes Logo.
const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';
const LOGO_DIR = '/config/plugins/configurations/Jellyfin.Plugin.JellyfinEnhanced/custom_branding';

let failed = 0;
const log = (line) => { console.log(line); appendFileSync(`${OUT}/report.md`, line + '\n'); };
const check = (name, ok, detail = '') => {
  if (!ok) failed++;
  log(`- ${ok ? '✅' : '❌'} ${name}${detail ? ` — ${detail}` : ''}`);
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const send = (url, method, body, headers = {}) => fetch(url, { method, headers: { 'Content-Type': 'application/json', Authorization: CLIENT, ...headers }, body: JSON.stringify(body) });
const resetMails = async () => ((await (await fetch(`${MAIL}/api/v1/messages?limit=100`)).json()).messages ?? [])
  .filter((m) => m.Subject.includes('zurücksetzen') && m.To.some((t) => t.Address === 'max@test.local')).length;
// Höhen aller sichtbaren Eingabefelder (ohne Ankreuzfelder und Textbereiche).
const fieldHeights = (page) => page.evaluate(() => [...document.querySelectorAll('#loginPage input.emby-input')]
  .filter((n) => n.getClientRects().length)
  .map((n) => Math.round(n.getBoundingClientRect().height)));
const isHigh = (heights) => heights.length > 0 && heights.every((h) => Math.abs(h - 44) <= 2);

// Prüft das Tab-Symbol: ohne eigenes das von Jellyfin, sonst das aus Jellyfin Enhanced.
async function favicon() {
  const fallback = await fetch(`${JF}/JellySignup/Favicon`);
  const size = (await fallback.arrayBuffer()).byteLength;
  check('Ohne eigenes Favicon kommt das von Jellyfin', fallback.status === 200 && fallback.headers.get('content-type') === 'image/x-icon' && size > 100, `HTTP ${fallback.status}, ${size} Bytes`);
  execFileSync('docker', ['exec', 'jsu-jellyfin', 'sh', '-c', `mkdir -p ${LOGO_DIR} && echo ${PNG} | base64 -d > ${LOGO_DIR}/favicon.ico`]);
  const own = await fetch(`${JF}/JellySignup/Favicon`);
  const same = Buffer.from(await own.arrayBuffer()).equals(Buffer.from(PNG, 'base64'));
  check('Favicon aus Jellyfin Enhanced wird ausgeliefert', own.status === 200 && own.headers.get('content-type') === 'image/x-icon' && same, `HTTP ${own.status}`);
  for (const name of ['Signup', 'Confirm', 'Reset']) {
    const html = await (await fetch(`${JF}/JellySignup/${name}`)).text();
    check(`Seite ${name} bindet das Favicon ein`, html.includes('<link rel="icon" href="Favicon">'));
  }
}

// Misst die gestaltete Anmeldeseite an Desktop und Handy und schaltet das Design einmal ab.
async function loginDesign(auth) {
  const put = async (over) => (await send(`${JF}/JellySignup/Admin/Settings`, 'PUT', { ...SETTINGS, ...over }, auth)).json();
  const css = async () => (await (await fetch(`${JF}/Branding/Configuration`)).json()).CustomCss ?? '';

  check('Ohne hochgeladenes Logo liefert /Logo nichts', (await fetch(`${JF}/JellySignup/Logo`)).status === 404);
  execFileSync('docker', ['exec', 'jsu-jellyfin', 'sh', '-c', `mkdir -p ${LOGO_DIR} && echo ${PNG} | base64 -d > ${LOGO_DIR}/banner-light.png`]);
  const saved = await put({ Enabled: true });
  const logo = await fetch(`${JF}/JellySignup/Logo`);
  check('Logo aus Jellyfin Enhanced wird ausgeliefert', saved.Success === true && logo.status === 200 && logo.headers.get('content-type') === 'image/png', `HTTP ${logo.status}`);

  const browser = await chromium.launch();
  try {
    for (const [label, viewport, shot] of [['Desktop', { width: 1280, height: 900 }, 'design-anmeldung'], ['Handy', { width: 390, height: 844 }, 'design-handy']]) {
      const context = await browser.newContext({ locale: 'de-DE', viewport });
      const p = await context.newPage();
      await p.goto(`${JF}/web/index.html#/login`);
      await p.waitForSelector('#loginPage a[href="../JellySignup/Signup"]', { timeout: 60000 });
      await sleep(2000);
      if (!(await p.isVisible('#txtManualName'))) await p.click('#loginPage .btnManual');
      await sleep(1000);
      const m = await p.evaluate(() => {
        const q = (s) => document.querySelector('#loginPage ' + s);
        const card = document.querySelector('#loginPage>.padded-bottom-page');
        const width = (n) => (n && n.getClientRects().length ? Math.round(n.getBoundingClientRect().width) : 0);
        const forgot = [...document.querySelectorAll('#loginPage a, #loginPage button')]
          .filter((n) => n.getClientRects().length && /Passwort vergessen/.test(n.textContent));
        return {
          radius: getComputedStyle(card).borderTopLeftRadius,
          card: width(card),
          logo: getComputedStyle(card, '::before').backgroundImage,
          forgot: forgot.length,
          own: forgot.every((n) => n.getAttribute('href') === '../JellySignup/Reset'),
          submit: width(q('.manualLoginForm .button-submit')),
          signup: width(q('a[href="../JellySignup/Signup"]')),
          quick: width(q('.btnQuick')),
          scroll: document.documentElement.scrollWidth,
          view: innerWidth
        };
      });
      check(`${label}: Anmeldung als Karte`, m.radius === '22px' && m.card <= 440 && m.scroll <= m.view + 1, `Ecken ${m.radius}, Karte ${m.card} px, Seite ${m.scroll} von ${m.view} px`);
      check(`${label}: Logo in der Karte`, m.logo.includes('JellySignup/Logo'), m.logo.slice(0, 120));
      check(`${label}: "Passwort vergessen" genau einmal`, m.forgot === 1 && m.own, `${m.forgot}-mal sichtbar`);
      check(`${label}: "Konto erstellen" so breit wie "Einloggen"`, m.submit > 0 && Math.abs(m.signup - m.submit) <= 2, `${m.signup} / ${m.submit} px`);
      check(`${label}: Quick Connect so breit wie "Einloggen"`, m.quick === 0 || Math.abs(m.quick - m.submit) <= 2, `${m.quick} / ${m.submit} px`);
      const loginFields = await fieldHeights(p);
      check(`${label}: Felder der Anmeldung 44 px hoch`, isHigh(loginFields), `${loginFields.join(', ')} px`);
      await p.screenshot({ path: `${OUT}/${shot}.png`, fullPage: true });

      const s = await context.newPage();
      await s.goto(`${JF}/JellySignup/Signup`);
      await s.waitForSelector('html[data-jsu-theme="login"]', { timeout: 30000 });
      await sleep(1000);
      const signupFields = await fieldHeights(s);
      check(`${label}: Felder der Registrierung 44 px hoch`, isHigh(signupFields), `${signupFields.join(', ')} px`);
      const message = Math.round((await s.locator('#fMsg').boundingBox())?.height ?? 0);
      check(`${label}: Nachrichtenfeld mehrzeilig`, message >= 130, `${message} px hoch`);
      await context.close();
    }
  } finally {
    await browser.close();
  }

  await put({ Enabled: true, LoginDesign: false });
  const off = await css();
  check('Design abschaltbar, Ausblenden bleibt', !off.includes('jellysignup-design') && off.includes('btnForgotPassword'));
  await put({ Enabled: true, LoginDesign: true });
  check('Design wieder an', (await css()).includes('jellysignup-design'));
}

// Klickt die Admin-Seite einmal ganz durch.
async function adminPage() {
  const browser = await chromium.launch();
  try {
    const p = await browser.newPage({ locale: 'de-DE', viewport: { width: 1400, height: 950 } });
    const errors = [];
    p.on('pageerror', (e) => errors.push(e.message));
    p.on('dialog', (d) => d.dismiss());
    await p.goto(`${JF}/web/index.html#/login`);
    await p.waitForSelector('#loginPage', { timeout: 60000 });
    await sleep(2000);
    if (!(await p.isVisible('#txtManualName'))) await p.click('#loginPage .btnManual');
    await p.fill('#txtManualName', 'admin');
    await p.fill('#txtManualPassword', 'Admin-Test-Passwort-1');
    await p.click('#loginPage .manualLoginForm button[type=submit]');
    await p.waitForFunction(() => !location.hash.includes('login'), null, { timeout: 30000 });
    await p.goto(`${JF}/web/index.html#/configurationpage?name=JellySignup`);
    const root = p.locator('#JellySignupPage');
    await root.locator('#jsState:has-text("Registrierung")').waitFor({ timeout: 30000 });
    const tab = (name) => root.getByRole('button', { name, exact: true }).click();
    const oneLine = async (selector) => {
      const h = (await root.locator(selector).boundingBox())?.height ?? 0;
      check(`Auswahlfeld ${selector} einzeilig`, h > 20 && h < 55, `${Math.round(h)} px hoch`);
    };

    await tab('Einladungen');
    check('Reiter Einladungen zeigt den Code', (await root.locator('#jsInvites tr').count()) > 0 && await root.locator('#iCreate').isVisible());
    await oneLine('#iProfile');
    await p.screenshot({ path: `${OUT}/admin-einladungen.png`, fullPage: true });

    await tab('Profile');
    check('Profilformular anfangs zu', await root.locator('#pForm').isHidden());
    await root.locator('#jsProfiles tr', { hasText: 'Standard' }).getByRole('button', { name: 'Bearbeiten' }).click();
    check('Bearbeiten öffnet das Formular mit Werten', (await root.locator('#pName').inputValue()) === 'Standard' && await root.locator('#pAmount').isVisible());
    await oneLine('#pTemplate');
    await p.screenshot({ path: `${OUT}/admin-profile.png`, fullPage: true });
    await root.locator('#pCancel').click();
    await root.locator('#pNew').click();
    check('Neues Profil: Formular leer, Beitragsfelder zu', (await root.locator('#pName').inputValue()) === '' && await root.locator('#pAmount').isHidden());

    await tab('Einstellungen');
    check('Abschnitte anfangs zugeklappt bis auf Allgemein', await root.locator('#sPublicUrl').isVisible() && await root.locator('#sHost').isHidden());
    check('Schalter für das Design ist an', await root.locator('#sDesign').isChecked());
    await p.screenshot({ path: `${OUT}/admin-einstellungen.png`, fullPage: true });
    await root.locator('summary', { hasText: 'E-Mail (SMTP)' }).click();
    check('Abschnitt E-Mail lässt sich aufklappen', await root.locator('#sHost').isVisible());
    await oneLine('#sSecurity');
    check('Keine Skriptfehler auf der Admin-Seite', errors.length === 0, errors.join(' | ').slice(0, 300));
  } finally {
    await browser.close();
  }
}

log('\n## Zusammenspiel und Grenzen\n');
try {
  const html = await (await fetch(`${JF}/web/index.html`)).text();
  check('Skripte von JellySignup und Zahlungsstatus stehen nebeneinander', html.includes('JellySignup/client.js') && html.includes('PaymentTracker/ClientScript'));

  const login = await (await send(`${JF}/Users/AuthenticateByName`, 'POST', { Username: 'admin', Pw: 'Admin-Test-Passwort-1' })).json();
  const auth = { Authorization: `${CLIENT}, Token="${login.AccessToken}"` };
  const saved = await (await send(`${JF}/JellySignup/Admin/Settings`, 'PUT', SETTINGS, auth)).json();
  check('Reset für die Prüfung wieder eingeschaltet', saved.Success === true, saved.Message);

  const before = await resetMails();
  check('Reset über den Benutzernamen hat wirklich eine zweite Mail verschickt', before === 2, `${before} Mail(s)`);
  const again = await send(`${JF}/JellySignup/ResetRequest`, 'POST', { Login: 'Max Mustermann' }, { 'X-Forwarded-For': '10.0.9.1' });
  await sleep(5000);
  const after = await resetMails();
  check('Höchstens ein Reset-Link je Konto in 5 Minuten', again.status === 200 && after === before, `HTTP ${again.status}, ${after} Mail(s)`);

  log('\n## Favicon\n');
  await favicon();

  log('\n## Anmeldeseite\n');
  await loginDesign(auth);

  log('\n## Admin-Seite\n');
  await adminPage();
} catch (e) {
  check('Ergänzende Prüfungen', false, `Abbruch: ${String(e.message).slice(0, 300)}`);
}
log(`\n**Ergänzende Prüfungen: ${failed === 0 ? 'alle bestanden' : `${failed} fehlgeschlagen`}.**`);
process.exit(failed === 0 ? 0 : 1);
