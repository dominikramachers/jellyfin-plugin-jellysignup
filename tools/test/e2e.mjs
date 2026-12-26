// Spielt den ganzen Ablauf gegen ein echtes Jellyfin durch und schreibt testresults/report.md.
import { appendFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import http from 'node:http';
import { chromium } from 'playwright';

const OUT = process.env.OUT;
const JF = 'http://127.0.0.1:8096';
const SEERR = 'http://127.0.0.1:5055';
const MAIL = 'http://127.0.0.1:8025';
const PUBLIC = 'https://jellyfin.test.local';
const ADMIN = { name: 'admin', pw: 'Admin-Test-Passwort-1' };
const MAX = { name: 'Max Mustermann', email: 'max@test.local', pw: 'Ganz-geheim-12345', pw2: 'Neues-Passwort-67890' };
const XSS = '<img src=x onerror=alert(1)>';

let failed = 0;
const log = (line) => { console.log(line); appendFileSync(`${OUT}/report.md`, line + '\n'); };
const section = (title) => log(`\n## ${title}\n`);
function check(name, ok, detail = '') {
  if (!ok) failed++;
  log(`- ${ok ? '✅' : '❌'} ${name}${detail ? ` — ${detail}` : ''}`);
  return ok;
}
async function step(name, fn) {
  try { await fn(); } catch (e) { check(name, false, `Abbruch: ${String(e.message).split('\n')[0].slice(0, 300)}`); }
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function until(fn, seconds, what) {
  const end = Date.now() + seconds * 1000;
  let last;
  while (Date.now() < end) {
    try { const v = await fn(); if (v) return v; } catch (e) { last = e; }
    await sleep(1000);
  }
  throw new Error(`Zeitüberschreitung: ${what}${last ? ` (${last.message})` : ''}`);
}

const CLIENT = 'MediaBrowser Client="e2e", Device="e2e", DeviceId="e2e", Version="1"';
async function req(url, { method = 'GET', body, token, headers = {} } = {}) {
  const h = { ...headers };
  if (body !== undefined) h['Content-Type'] = 'application/json';
  if (url.startsWith(JF)) h.Authorization = token ? `${CLIENT}, Token="${token}"` : CLIENT;
  const r = await fetch(url, { method, headers: h, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await r.text();
  let json = null;
  try { json = JSON.parse(text); } catch { /* kein JSON */ }
  return { status: r.status, json, text, headers: r.headers };
}
const login = async (name, pw) => req(`${JF}/Users/AuthenticateByName`, { method: 'POST', body: { Username: name, Pw: pw } });
// Jede Prüfung bekommt eine eigene Besucheradresse; das geht nur, weil 127.0.0.1 als Proxy eingetragen ist.
const from = (ip) => ({ 'X-Forwarded-For': ip });

const hooks = [];
const hookServer = http.createServer((q, s) => {
  let data = '';
  q.on('data', (c) => { data += c; });
  q.on('end', () => { hooks.push(data); s.end('ok'); });
}).listen(9999);

async function mails(to) {
  const list = (await req(`${MAIL}/api/v1/messages?limit=100`)).json?.messages ?? [];
  const hits = list.filter((m) => m.To.some((t) => t.Address === to));
  return Promise.all(hits.map(async (m) => ({ subject: m.Subject, text: (await req(`${MAIL}/api/v1/message/${m.ID}`)).json.Text })));
}
const mail = (to, subject, seconds = 30) => until(async () => (await mails(to)).find((m) => m.subject.includes(subject)), seconds, `Mail "${subject}" an ${to}`);
const linkIn = (text) => text.match(/https:\/\/jellyfin\.test\.local\/JellySignup\/\S+/)?.[0];

const inContainer = (...args) => execFileSync('docker', ['exec', 'jsu-jellyfin', ...args]).toString();

async function waitForJellyfin() {
  await until(async () => (await req(`${JF}/health`)).text.includes('Healthy'), 180, 'Jellyfin startet');
  await until(async () => (await req(`${JF}/System/Info/Public`)).status === 200, 60, 'Jellyfin antwortet');
}

const PROPS = ['backgroundColor', 'color', 'borderTopLeftRadius', 'borderTopColor', 'borderTopWidth', 'fontFamily', 'fontSize', 'fontWeight'];
async function styles(page, selectors) {
  // Ohne Fokus vergleichen: die Anmeldeseite setzt ihn selbst ins erste Feld.
  await page.evaluate(() => document.activeElement?.blur());
  await sleep(800);
  return page.evaluate(([sel, props]) => Object.fromEntries(Object.entries(sel).map(([key, s]) => {
    const node = document.querySelector(s);
    if (!node) return [key, null];
    const cs = getComputedStyle(node);
    return [key, Object.fromEntries(props.map((p) => [p, cs[p]]))];
  })), [selectors, PROPS]);
}
const LOGIN_SEL = { Eingabefeld: '#loginPage #txtManualName', Knopf: '#loginPage .manualLoginForm .button-submit', Beschriftung: '#loginPage .manualLoginForm .inputLabel', Seite: 'body', Hintergrund: '.backgroundContainer' };
const PAGE_SEL = { Eingabefeld: '#fUser', Knopf: '#signup button[type=submit]', Beschriftung: 'label[for=fUser]', Seite: 'body', Hintergrund: '.backgroundContainer' };

// Ersatz fürs Hinsehen: nichts überlappt, nichts ragt heraus, alles bedienbar.
async function checkLayout(page, label) {
  const m = await page.evaluate(() => {
    const box = (s) => document.querySelector(s)?.getBoundingClientRect();
    const header = document.querySelector('.jsu-header');
    const brand = header && getComputedStyle(header).display !== 'none' ? header.getBoundingClientRect() : null;
    return {
      width: innerWidth,
      scroll: document.documentElement.scrollWidth,
      headerBottom: brand?.height ? brand.bottom : 0,
      title: box('#signup h1'),
      input: box('#fUser'),
      button: box('#signup button[type=submit]'),
      theme: getComputedStyle(document.getElementById('reactRoot')).opacity,
      classes: document.documentElement.className
    };
  });
  check(`${label}: nichts ragt seitlich heraus`, m.scroll <= m.width + 1, `${m.scroll} von ${m.width} px`);
  check(`${label}: Kopfzeile verdeckt die Überschrift nicht`, m.title.top >= m.headerBottom - 1, `Überschrift ab ${Math.round(m.title.top)}, Kopfzeile bis ${Math.round(m.headerBottom)}`);
  check(`${label}: Felder breit genug und mittig`, m.input.width >= Math.min(260, m.width - 80) && Math.abs((m.input.left + m.input.right) / 2 - m.width / 2) < 20, `Feld ${Math.round(m.input.left)}–${Math.round(m.input.right)}`);
  check(`${label}: Seite sichtbar`, m.theme === '1' && m.button.height > 25, m.classes);
  // Die Schaltfläche muss durch Scrollen erreichbar und anklickbar sein.
  await page.locator('#signup button[type=submit]').scrollIntoViewIfNeeded();
  const hit = await page.evaluate(() => {
    const b = document.querySelector('#signup button[type=submit]').getBoundingClientRect();
    const node = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
    return !!node?.closest('#signup button[type=submit]');
  });
  check(`${label}: Knopf erreichbar`, hit);
}

async function compareTheme(context, label, shot) {
  const a = await context.newPage();
  await a.goto(`${JF}/web/index.html#/login`);
  await a.waitForSelector('#loginPage #txtManualName', { state: 'attached', timeout: 60000 });
  await sleep(3000);
  const expected = await styles(a, LOGIN_SEL);
  if (shot) await a.screenshot({ path: `${OUT}/${shot}-anmeldung.png`, fullPage: true });
  const b = await context.newPage();
  await b.goto(`${JF}/JellySignup/Signup`);
  await b.waitForSelector('html[data-jsu-theme]', { timeout: 30000 });
  await sleep(1500);
  check(`${label}: Stile der Anmeldeseite geladen`, (await b.getAttribute('html', 'data-jsu-theme')) === 'login');
  const actual = await styles(b, PAGE_SEL);
  if (shot) await b.screenshot({ path: `${OUT}/${shot}-registrierung.png`, fullPage: true });
  for (const key of Object.keys(LOGIN_SEL)) {
    const diff = !expected[key] || !actual[key]
      ? ['Element fehlt']
      : PROPS.filter((p) => expected[key][p] !== actual[key][p]).map((p) => `${p}: Anmeldung ${expected[key][p]} / Registrierung ${actual[key][p]}`);
    check(`${label}: ${key} sieht aus wie auf der Anmeldeseite`, diff.length === 0, diff.join('; '));
  }
  await checkLayout(b, label);
  await a.close();
  await b.close();
}

async function main() {
  let token, apiKey, browser, profileId, code, templateId;
  const admin = (path, opt = {}) => req(`${JF}/JellySignup/Admin/${path}`, { ...opt, token });
  const jf = (path, opt = {}) => req(`${JF}/${path}`, { ...opt, token });
  const register = (ip, data) => req(`${JF}/JellySignup/Register`, { method: 'POST', headers: from(ip), body: data });
  const person = (over = {}) => ({ Code: code, Username: 'Erika Beispiel', Email: 'erika@test.local', Password: 'Ganz-geheim-12345', ...over });

  section('Einrichtung');
  await waitForJellyfin();
  await until(async () => (await req(`${JF}/Startup/Configuration`)).status === 200, 60, 'Einrichtungsassistent');
  await req(`${JF}/Startup/Configuration`, { method: 'POST', body: { UICulture: 'de', MetadataCountryCode: 'DE', PreferredMetadataLanguage: 'de' } });
  await req(`${JF}/Startup/User`);
  await req(`${JF}/Startup/User`, { method: 'POST', body: { Name: ADMIN.name, Password: ADMIN.pw } });
  await req(`${JF}/Startup/RemoteAccess`, { method: 'POST', body: { EnableRemoteAccess: true } });
  await req(`${JF}/Startup/Complete`, { method: 'POST' });
  token = (await login(ADMIN.name, ADMIN.pw)).json.AccessToken;
  const net = (await jf('System/Configuration/network')).json;
  await jf('System/Configuration/network', { method: 'POST', body: { ...net, KnownProxies: ['127.0.0.1'] } });
  execFileSync('docker', ['restart', 'jsu-jellyfin']);
  await sleep(5000);
  await waitForJellyfin();
  token = (await login(ADMIN.name, ADMIN.pw)).json.AccessToken;
  const plugins = (await jf('Plugins')).json;
  for (const name of ['JellySignup', 'SleekFin', 'File Transformation', 'Payment Tracker']) {
    const p = plugins.find((x) => x.Name === name);
    check(`Plugin ${name} geladen`, p?.Status === 'Active', p ? `Status ${p.Status}` : 'fehlt');
  }

  await step('Seerr einrichten', async () => {
    await until(async () => (await req(`${SEERR}/api/v1/status`)).status === 200, 120, 'Seerr startet');
    const auth = await req(`${SEERR}/api/v1/auth/jellyfin`, { method: 'POST', body: { username: ADMIN.name, password: ADMIN.pw, hostname: '127.0.0.1', port: 8096, useSsl: false, urlBase: '', email: 'admin@test.local', serverType: 2 } });
    const cookie = auth.headers.get('set-cookie')?.split(';')[0];
    if (!cookie) throw new Error(`Seerr-Anmeldung ${auth.status}: ${auth.text.slice(0, 200)}`);
    const h = { Cookie: cookie };
    apiKey = (await req(`${SEERR}/api/v1/settings/main`, { headers: h })).json.apiKey;
    await req(`${SEERR}/api/v1/settings/initialize`, { method: 'POST', headers: h });
    const smtp = await req(`${SEERR}/api/v1/settings/notifications/email`, { method: 'POST', headers: h, body: { enabled: true, types: 0, options: { emailFrom: 'noreply@test.local', smtpHost: '127.0.0.1', smtpPort: 1025, secure: false, ignoreTls: true, requireTls: false, authUser: '', authPass: '', senderName: 'Testserver', allowSelfSigned: false } } });
    check('Seerr eingerichtet samt SMTP', smtp.status === 200 && !!apiKey, `HTTP ${smtp.status}`);
  });

  section('Einstellungen');
  const settings = {
    Enabled: true, ResetEnabled: true, PublicUrl: PUBLIC, ServerDisplayName: 'Testserver', SeerrUrl: SEERR, SeerrPublicUrl: 'https://seerr.test.local', SeerrApiKey: apiKey,
    SmtpHost: '127.0.0.1', SmtpPort: 1025, SmtpSecurity: 'none', SmtpFrom: 'noreply@test.local', SmtpSenderName: 'Testserver',
    NotifyPush: true, WebhookUrl: 'http://127.0.0.1:9999/hook', NotifyEmail: true, AdminEmails: 'chef@test.local', MaxOpenRequests: 25
  };
  await step('Einstellungen', async () => {
    check('Adresse ohne https wird abgelehnt', (await admin('Settings', { method: 'PUT', body: { ...settings, PublicUrl: 'http://x.test' } })).json.Success === false);
    const saved = await admin('Settings', { method: 'PUT', body: settings });
    check('Speichern', saved.json?.Success === true, saved.json?.Message ?? `HTTP ${saved.status}`);
    const read = await admin('Settings');
    check('Geheimnisse werden nie zurückgegeben', !read.text.includes(apiKey) && !read.text.includes('/hook'));
    for (const [label, path, body] of [['SMTP aus Seerr übernehmen', 'Settings/ImportSmtp'], ['Passwort-Test', 'HashTest'], ['Testmail', 'TestMail', { To: 'test@test.local' }], ['Test-Push', 'TestPush'], ['Test-Mail an Admins', 'TestAdminMail']]) {
      const r = await admin(path, { method: 'POST', body });
      check(label, r.json?.Success === true, r.json?.Message ?? `HTTP ${r.status}`);
    }
    hooks.length = 0;
    await req(`${MAIL}/api/v1/messages`, { method: 'DELETE' });
    const branding = (await req(`${JF}/Branding/Configuration`)).json;
    check('Button "Konto erstellen" auf der Anmeldeseite eingetragen', branding.LoginDisclaimer?.includes('Konto erstellen'));
    check('"Passwort vergessen?" eingetragen, Jellyfins Knopf ausgeblendet', branding.LoginDisclaimer?.includes('JellySignup/Reset') && branding.CustomCss?.includes('btnForgotPassword'));
    // Eigene Texte dazu: müssen erhalten bleiben und auf die Registrierung durchschlagen.
    await jf('System/Configuration/branding', { method: 'POST', body: { ...branding, LoginDisclaimer: `Eigener Hinweis\n\n${branding.LoginDisclaimer}`, CustomCss: `${branding.CustomCss}\n.emby-input { border-radius: 17px !important; }` } });
    check('Skript in die Weboberfläche eingetragen', (await req(`${JF}/web/index.html`)).text.includes('JellySignup/client.js'));
  });

  await step('Profil und Code', async () => {
    templateId = (await jf('Users/New', { method: 'POST', body: { Name: 'vorlage' } })).json.Id;
    const policy = (await jf(`Users/${templateId}`)).json.Policy;
    await jf(`Users/${templateId}/Policy`, { method: 'POST', body: { ...policy, IsDisabled: true, EnableContentDownloading: false, MaxActiveSessions: 2 } });
    const saved = await admin('Profiles', { method: 'POST', body: { Name: 'Standard', TemplateUserId: templateId, SeerrCustom: true, SeerrPermissions: 2 | 32 | 128, PaymentEnabled: true, PaymentAmount: 5, PaymentDueDay: 3 } });
    const profile = (await admin('Profiles')).json.find((p) => p.Name === 'Standard');
    profileId = profile?.Id;
    check('Profil angelegt', saved.json.Success === true && !!profileId, saved.json.Message);
    check('Admin-Recht in Seerr wird aus dem Profil entfernt', profile?.SeerrPermissions === 160, `Rechte ${profile?.SeerrPermissions}`);
    code = (await admin('Invites', { method: 'POST', body: { Note: 'Test', MaxUses: 4, ProfileId: profileId } })).json.Code;
    check('Einladungscode erstellt', /^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$/.test(code));
  });

  section('Sicherheit ohne Anmeldung');
  await step('Zugriff', async () => {
    for (const path of ['Requests', 'Settings', 'Invites', 'Profiles', 'Users', 'Count']) {
      const r = await req(`${JF}/JellySignup/Admin/${path}`);
      check(`Admin/${path} ohne Anmeldung gesperrt`, r.status === 401, `HTTP ${r.status}`);
    }
    const page = await req(`${JF}/JellySignup/Signup`);
    check('Sicherheits-Header gesetzt', page.headers.get('content-security-policy')?.includes("script-src 'self'") && page.headers.get('x-frame-options') === 'DENY');
    const bad = [];
    for (let i = 0; i < 6; i++) bad.push((await register('10.0.0.1', person({ Code: 'AAAA-AAAA-AAAA' }))).status);
    check('Falsche Codes werden nach 5 Versuchen gebremst', bad.slice(0, 5).every((s) => s === 400) && bad[5] === 429, bad.join(','));
    check('Sperre gilt nur für diese Adresse', (await register('10.0.0.2', person({ Code: 'AAAA-AAAA-AAAA' }))).status === 400);
    check('Kurzes Passwort abgelehnt', (await register('10.0.0.3', person({ Password: 'kurz' }))).status === 400);
    check('Ungültige E-Mail abgelehnt', (await register('10.0.0.3', person({ Email: 'x@y' }))).status === 400);
    check('Vorhandener Benutzername abgelehnt', (await register('10.0.0.3', person({ Username: 'admin' }))).status === 409);
    check('Kein Übergriff auf Pfade im Namen', (await register('10.0.0.3', person({ Username: '../admin' }))).status === 400);
  });

  browser = await chromium.launch();
  const visitor = await browser.newContext({ locale: 'de-DE', viewport: { width: 1280, height: 900 } });
  let dialogs = 0;
  visitor.on('page', (p) => p.on('dialog', (d) => { dialogs++; d.dismiss(); }));

  section('Theme (SleekFin und eigenes CSS)');
  await step('Theme', async () => {
    await compareTheme(visitor, 'Desktop', 'theme');
    const phone = await browser.newContext({ locale: 'de-DE', viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    await compareTheme(phone, 'Handy', 'handy');
    await phone.close();
  });
  await step('Button auf der Anmeldeseite', async () => {
    const p = await visitor.newPage();
    await p.goto(`${JF}/web/index.html#/login`);
    const link = p.getByRole('link', { name: 'Konto erstellen' });
    await link.waitFor({ timeout: 60000 });
    await sleep(2500);
    const look = await link.evaluate((n) => ({ bg: getComputedStyle(n).backgroundColor, w: n.getBoundingClientRect().width, cls: n.className }));
    check('"Konto erstellen" sieht aus wie ein Knopf', look.bg !== 'rgba(0, 0, 0, 0)' && look.w > 100, `${look.bg}, ${Math.round(look.w)} px, ${look.cls}`);
    await p.screenshot({ path: `${OUT}/anmeldung-mit-knopf.png`, fullPage: true });
    let newTab = null;
    p.context().once('page', (x) => { newTab = x; });
    await link.click();
    await until(() => /JellySignup\/Signup/.test((newTab ?? p).url()), 20, 'Registrierung öffnet sich');
    check('Button öffnet die Registrierung im selben Tab', newTab === null);
    if (newTab) await newTab.close();
    await p.close();
  });

  section('Registrierung und Bestätigung');
  await step('Registrierung', async () => {
    const p = await visitor.newPage();
    await p.goto(`${JF}/JellySignup/Signup#code=${code}`);
    await p.waitForSelector('html[data-jsu-theme]', { timeout: 30000 });
    check('Code aus dem Link übernommen und aus der Adresszeile entfernt', (await p.inputValue('#fCode')) === code && !p.url().includes('code='));
    await p.fill('#fUser', MAX.name);
    await p.fill('#fMail', MAX.email);
    await p.fill('#fPass', MAX.pw);
    await p.fill('#fPass2', MAX.pw);
    await p.fill('#fMsg', XSS);
    await p.click('#signup button[type=submit]');
    await p.waitForSelector('#result.ok:has-text("E-Mail")', { timeout: 30000 });
    check('Formular abgeschickt', true);
    const m = await mail(MAX.email, 'bestätigen');
    const link = linkIn(m.text);
    check('Bestätigungsmail mit Link auf die eingestellte Adresse', !!link?.startsWith(`${PUBLIC}/JellySignup/Confirm#token=`));
    check('Bestätigungsmail ohne Passwort und Benutzereingaben', !m.text.includes(MAX.pw) && !m.text.includes(MAX.name));
    check('Vor der Genehmigung keine Anmeldung', (await login(MAX.name, MAX.pw)).status === 401);
    check('Unbestätigte Anfrage meldet nichts', hooks.length === 0);
    await p.goto(link.replace(PUBLIC, JF));
    await p.waitForSelector('html[data-jsu-theme]', { timeout: 30000 });
    await p.click('#confirm');
    await p.waitForSelector('#result.ok:has-text("Bestätigt")', { timeout: 20000 });
    check('E-Mail bestätigt', true);
    const again = await req(`${JF}/JellySignup/Confirm`, { method: 'POST', headers: from('10.0.0.4'), body: { Token: link.split('token=')[1] } });
    check('Bestätigungslink nur einmal nutzbar', again.status === 400, `HTTP ${again.status}`);
    await p.close();
    const data = inContainer('cat', '/config/data/jellysignup/data.json');
    check('Passwort nirgends im Klartext gespeichert', !data.includes(MAX.pw) && data.includes('PBKDF2'));
    check('Datendateien nur für den Dienst lesbar', inContainer('stat', '-c', '%a', '/config/data/jellysignup/data.json', '/config/data/jellysignup/secrets.json').trim().split('\n').every((x) => x === '600'));
  });

  section('Benachrichtigung der Admins');
  await step('Benachrichtigung', async () => {
    await until(() => hooks.length > 0, 30, 'Webhook');
    check('Push über Webhook', hooks[0].includes(MAX.name) && !hooks[0].includes(MAX.email), hooks[0].slice(0, 200));
    await mail('chef@test.local', 'Registrierung');
    check('E-Mail an die Admins', true);
    const entries = (await jf('System/ActivityLog/Entries?limit=50')).json.Items;
    check('Eintrag im Aktivitätsprotokoll', entries.some((e) => e.Name.startsWith('Neue Registrierungsanfrage')));
  });

  let erikaToken;
  await step('Zweite Anfrage', async () => {
    const r = await register('10.0.0.5', person());
    erikaToken = linkIn((await mail('erika@test.local', 'bestätigen')).text)?.split('token=')[1];
    await req(`${JF}/JellySignup/Confirm`, { method: 'POST', headers: from('10.0.0.5'), body: { Token: erikaToken } });
    await sleep(15000);
    check('Zweite Anfrage innerhalb von 10 Minuten löst keinen weiteren Push aus', r.status === 200 && hooks.length === 1, `${hooks.length} Meldung(en)`);
  });

  section('Genehmigen im Admin-Reiter');
  const boss = await browser.newContext({ locale: 'de-DE', viewport: { width: 1400, height: 950 } });
  await step('Admin-Oberfläche', async () => {
    const p = await boss.newPage();
    let alerts = 0;
    p.on('dialog', (d) => {
      if (d.type() === 'alert') { alerts++; return d.dismiss(); }
      return d.accept(d.type() === 'prompt' ? 'Kein Platz mehr' : undefined);
    });
    await p.goto(`${JF}/web/index.html#/login`);
    await p.waitForSelector('#loginPage', { timeout: 60000 });
    await sleep(2000);
    if (!(await p.isVisible('#txtManualName'))) await p.click('#loginPage .btnManual');
    await p.fill('#txtManualName', ADMIN.name);
    await p.fill('#txtManualPassword', ADMIN.pw);
    await p.click('#loginPage .manualLoginForm button[type=submit]');
    await until(() => !p.url().includes('#/login'), 30, 'Anmeldung als Admin');
    await step('Popup', async () => {
      await p.getByText(/Anfragen? warte[nt] auf Genehmigung/).first().waitFor({ timeout: 40000 });
      check('Popup beim angemeldeten Admin', true);
    });
    await step('Badge', async () => {
      try {
        await p.locator('.jsu-badge:visible').first().waitFor({ timeout: 45000 });
        check('Zahl-Badge sichtbar', (await p.locator('.jsu-badge:visible').first().innerText()) === '2');
      } catch {
        const info = await p.evaluate(() => ({
          skript: !!window.__jellySignupLoaded,
          badges: [...document.querySelectorAll('.jsu-badge')].map((b) => `${b.parentNode.tagName}.${b.parentNode.className} sichtbar=${b.getClientRects().length > 0}`),
          knoepfe: [...document.querySelectorAll('header button, .skinHeader button, [class*=header] button')].filter((b) => b.getClientRects().length).map((b) => `${b.className.slice(0, 90)} | ${b.getAttribute('aria-label') ?? b.title} | ${b.getAttribute('aria-controls') ?? ''}`).slice(0, 25)
        }));
        check('Zahl-Badge sichtbar', false, '```' + JSON.stringify(info, null, 1) + '```');
      }
      await p.screenshot({ path: `${OUT}/admin-badge.png` });
    });
    await p.goto(`${JF}/web/index.html#/configurationpage?name=JellySignup`);
    const row = p.locator('#jsOpen tr', { hasText: MAX.name });
    await row.waitFor({ timeout: 30000 });
    check('Eingaben erscheinen nur als Text (kein Skript ausgeführt)', (await row.innerText()).includes(XSS) && alerts === 0 && dialogs === 0);
    check('Profil des Codes vorausgewählt', (await row.locator('select').inputValue()) === profileId);
    await p.screenshot({ path: `${OUT}/admin-anfragen.png`, fullPage: true });
    await row.getByRole('button', { name: 'Genehmigen' }).click();
    await p.waitForSelector('#jsMsg:has-text("Konto")', { timeout: 60000 });
    const message = await p.innerText('#jsMsg');
    check('Genehmigen', message === `Konto für ${MAX.name} angelegt.`, message);
    const done = p.locator('#jsDone tr', { hasText: MAX.name });
    await done.waitFor({ timeout: 20000 });
    const stepsText = await done.innerText();
    for (const s of ['Jellyfin', 'Seerr', 'Zahlungsstatus', 'Mail']) check(`Schritt ${s} erledigt`, stepsText.includes(`${s} ✓`), stepsText.includes(`${s} ✓`) ? '' : stepsText.replace(/\s+/g, ' '));
    const other = p.locator('#jsOpen tr', { hasText: 'Erika Beispiel' });
    await other.getByRole('button', { name: 'Ablehnen' }).click();
    await p.locator('#jsDone tr', { hasText: 'Erika Beispiel' }).waitFor({ timeout: 30000 });
    check('Ablehnen', (await login('Erika Beispiel', 'Ganz-geheim-12345')).status === 401);
    check('Ablehnungsmail mit Begründung', (await mail('erika@test.local', 'abgelehnt')).text.includes('Kein Platz mehr'));
    await p.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await sleep(1000);
    await p.screenshot({ path: `${OUT}/admin-einstellungen.png`, fullPage: true });
    await p.close();
  });

  section('Ergebnis in Jellyfin, Seerr und Zahlungsstatus');
  let userId, userToken;
  await step('Konto', async () => {
    const r = await login(MAX.name, MAX.pw);
    check('Anmeldung mit dem bei der Registrierung gewählten Passwort', r.status === 200, `HTTP ${r.status}`);
    userId = r.json.User.Id;
    userToken = r.json.AccessToken;
    const p = r.json.User.Policy;
    check('Keine Admin-Rechte, nicht gesperrt', p.IsAdministrator === false && p.IsDisabled === false);
    check('Rechte vom Vorlage-Nutzer übernommen', p.EnableContentDownloading === false && p.MaxActiveSessions === 2);
    const denied = await req(`${JF}/JellySignup/Admin/Requests`, { token: userToken });
    check('Normaler Nutzer kommt nicht an die Admin-Schnittstelle', denied.status === 403, `HTTP ${denied.status}`);
    const stored = inContainer('cat', '/config/data/jellysignup/data.json');
    check('Passwort-Hash nach der Entscheidung gelöscht', !stored.includes('PBKDF2'));
  });
  await step('Seerr', async () => {
    const h = { 'X-Api-Key': apiKey };
    const user = (await req(`${SEERR}/api/v1/user?take=50`, { headers: h })).json.results.find((u) => u.jellyfinUserId?.replace(/-/g, '') === userId);
    check('In Seerr angelegt', !!user);
    check('E-Mail in Seerr gesetzt', user?.email === MAX.email, user?.email);
    check('Seerr-Rechte laut Profil', user?.permissions === 160, `Rechte ${user?.permissions}`);
    const n = (await req(`${SEERR}/api/v1/user/${user.id}/settings/notifications`, { headers: h })).json;
    check('E-Mail-Benachrichtigungen gesetzt', n.notificationTypes?.email === 76, JSON.stringify(n.notificationTypes));
    const main = (await req(`${SEERR}/api/v1/user/${user.id}/settings/main`, { headers: h })).json;
    check('Sprache Deutsch', main.locale === 'de', main.locale);
  });
  await step('Zahlungsstatus', async () => {
    const members = (await jf('PaymentTracker/Members')).json;
    const m = members.find((x) => (x.UserId ?? x.userId).replace(/-/g, '') === userId);
    check('Im Zahlungsstatus angelegt', (m?.Amount ?? m?.amount) === 5);
  });
  await step('Willkommensmail', async () => {
    const m = await mail(MAX.email, 'freigeschaltet');
    check('Willkommensmail mit Adressen', m.text.includes(PUBLIC) && m.text.includes('https://seerr.test.local') && m.text.includes('/JellySignup/Reset'));
    check('Willkommensmail ohne Passwort', !m.text.includes(MAX.pw));
  });

  section('Passwort vergessen');
  await step('Reset', async () => {
    const ask = (ip, value) => req(`${JF}/JellySignup/ResetRequest`, { method: 'POST', headers: from(ip), body: { Login: value } });
    await req(`${MAIL}/api/v1/messages`, { method: 'DELETE' });
    const unknown = await ask('10.0.1.1', 'gibtsnicht');
    const forAdmin = await ask('10.0.1.2', ADMIN.name);
    await sleep(5000);
    check('Unbekannt und Admin bekommen dieselbe Antwort, aber keine Mail', unknown.status === 200 && unknown.text === forAdmin.text && ((await req(`${MAIL}/api/v1/messages`)).json.total === 0));
    await ask('10.0.1.3', MAX.email);
    const link = linkIn((await mail(MAX.email, 'zurücksetzen')).text);
    check('Reset-Link auf die eingestellte Adresse', !!link?.startsWith(`${PUBLIC}/JellySignup/Reset#token=`));
    const p = await visitor.newPage();
    await p.goto(link.replace(PUBLIC, JF));
    await p.waitForSelector('html[data-jsu-theme]', { timeout: 30000 });
    await p.fill('#fNew', MAX.pw2);
    await p.fill('#fNew2', MAX.pw2);
    await p.click('#resetSet button[type=submit]');
    await p.waitForSelector('#result.ok:has-text("geändert")', { timeout: 30000 });
    await p.screenshot({ path: `${OUT}/passwort-neu.png` });
    await p.close();
    check('Altes Passwort gilt nicht mehr', (await login(MAX.name, MAX.pw)).status === 401);
    check('Neues Passwort gilt', (await login(MAX.name, MAX.pw2)).status === 200);
    check('Alte Sitzungen abgemeldet', (await req(`${JF}/Users/Me`, { token: userToken })).status === 401);
    const again = await req(`${JF}/JellySignup/Reset`, { method: 'POST', headers: from('10.0.1.4'), body: { Token: link.split('token=')[1], Password: 'Noch-ein-Passwort-1' } });
    check('Reset-Link nur einmal nutzbar', again.status === 400, `HTTP ${again.status}`);
    await ask('10.0.1.5', MAX.name);
    await mail(MAX.email, 'zurücksetzen');
    check('Reset auch über den Benutzernamen', true);
  });

  section('Grenzen und Abschalten');
  await step('Grenzen', async () => {
    const fresh = (await admin('Invites', { method: 'POST', body: { MaxUses: 1 } })).json.Code;
    const invite = (await admin('Invites')).json.find((i) => i.Hint === fresh.slice(-4));
    await admin(`Invites/${invite.Id}/Revoke`, { method: 'POST' });
    check('Widerrufener Code abgelehnt', (await register('10.0.2.1', person({ Code: fresh, Username: 'Neu Eins', Email: 'eins@test.local' }))).status === 400);
    const single = (await admin('Invites', { method: 'POST', body: { MaxUses: 1 } })).json.Code;
    const first = await register('10.0.2.2', person({ Code: single, Username: 'Neu Zwei', Email: 'zwei@test.local' }));
    const second = await register('10.0.2.3', person({ Code: single, Username: 'Neu Drei', Email: 'drei@test.local' }));
    check('Code mit einer Nutzung nimmt nur eine Anfrage', first.status === 200 && second.status === 400, `${first.status}, ${second.status}`);
    await admin('Settings', { method: 'PUT', body: { ...settings, Enabled: false, ResetEnabled: false, SeerrApiKey: '', WebhookUrl: '' } });
    const branding = (await req(`${JF}/Branding/Configuration`)).json;
    check('Abschalten entfernt Button und Link, eigener Text bleibt', !branding.LoginDisclaimer.includes('Konto erstellen') && !branding.LoginDisclaimer.includes('JellySignup') && branding.LoginDisclaimer.includes('Eigener Hinweis'));
    check('Eigenes CSS bleibt, Ausblenden entfernt', branding.CustomCss.includes('17px') && !branding.CustomCss.includes('btnForgotPassword'));
    check('Registrierung abgeschaltet', (await register('10.0.2.4', person())).status === 503);
  });

  await browser.close();
}

try {
  await main();
} catch (e) {
  check('Testlauf', false, `Abbruch: ${String(e.stack || e).slice(0, 600)}`);
}
hookServer.close();
log(`\n**${failed === 0 ? 'Alle Prüfungen bestanden.' : `${failed} Prüfung(en) fehlgeschlagen.`}**`);
process.exit(failed === 0 ? 0 : 1);
