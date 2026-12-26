// Ergänzende Prüfungen nach dem großen Ablauf (e2e.mjs); hängt an denselben Bericht an.
import { appendFileSync } from 'node:fs';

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
} catch (e) {
  check('Ergänzende Prüfungen', false, `Abbruch: ${String(e.message).slice(0, 300)}`);
}
log(`\n**Ergänzende Prüfungen: ${failed === 0 ? 'alle bestanden' : `${failed} fehlgeschlagen`}.**`);
process.exit(failed === 0 ? 0 : 1);
