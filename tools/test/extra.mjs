// Ergänzende Prüfungen nach dem großen Ablauf (e2e.mjs); hängt an denselben Bericht an.
import { appendFileSync } from 'node:fs';
import { chromium } from 'playwright';

const OUT = process.env.OUT;
const JF = 'http://127.0.0.1:8096';
const MAIL = 'http://127.0.0.1:8025';
const CLIENT = 'MediaBrowser Client="e2e", Device="e2e", DeviceId="e2e-extra", Version="1"';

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
  const saved = await (await send(`${JF}/JellySignup/Admin/Settings`, 'PUT', {
    Enabled: false, ResetEnabled: true, PublicUrl: 'https://jellyfin.test.local', ServerDisplayName: 'Testserver',
    SmtpHost: '127.0.0.1', SmtpPort: 1025, SmtpSecurity: 'none', SmtpFrom: 'noreply@test.local', SmtpSenderName: 'Testserver', MaxOpenRequests: 25
  }, auth)).json();
  check('Reset für die Prüfung wieder eingeschaltet', saved.Success === true, saved.Message);

  const before = await resetMails();
  check('Reset über den Benutzernamen hat wirklich eine zweite Mail verschickt', before === 2, `${before} Mail(s)`);
  const again = await send(`${JF}/JellySignup/ResetRequest`, 'POST', { Login: 'Max Mustermann' }, { 'X-Forwarded-For': '10.0.9.1' });
  await sleep(5000);
  const after = await resetMails();
  check('Höchstens ein Reset-Link je Konto in 5 Minuten', again.status === 200 && after === before, `HTTP ${again.status}, ${after} Mail(s)`);

  log('\n## Admin-Seite\n');
  await adminPage();
} catch (e) {
  check('Ergänzende Prüfungen', false, `Abbruch: ${String(e.message).slice(0, 300)}`);
}
log(`\n**Ergänzende Prüfungen: ${failed === 0 ? 'alle bestanden' : `${failed} fehlgeschlagen`}.**`);
process.exit(failed === 0 ? 0 : 1);
