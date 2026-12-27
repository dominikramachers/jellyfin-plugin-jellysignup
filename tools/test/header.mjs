// Die Anmeldeseite kommt ohne Kopfleiste aus, nach dem Anmelden ist sie wieder da.
import { appendFileSync } from 'node:fs';
import { chromium } from 'playwright';

const OUT = process.env.OUT;
const JF = 'http://127.0.0.1:8096';
let failed = 0;
const log = (line) => { console.log(line); appendFileSync(`${OUT}/report.md`, line + '\n'); };
const check = (name, ok, detail = '') => {
  if (!ok) failed++;
  log(`- ${ok ? '✅' : '❌'} ${name}${detail ? ` — ${detail}` : ''}`);
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const headers = (page) => page.evaluate(() => [...document.querySelectorAll('.skinHeader, header.MuiAppBar-root')]
  .filter((n) => n.getClientRects().length && getComputedStyle(n).visibility !== 'hidden').length);

log('\n## Kopfleiste\n');
const browser = await chromium.launch();
try {
  for (const [label, viewport] of [['Desktop', { width: 1280, height: 900 }], ['Handy', { width: 390, height: 844 }], ['Flaches Fenster', { width: 1280, height: 560 }]]) {
    const context = await browser.newContext({ locale: 'de-DE', viewport });
    const p = await context.newPage();
    await p.goto(`${JF}/web/index.html#/login`);
    await p.waitForSelector('#loginPage a[href="../JellySignup/Signup"]', { timeout: 60000 });
    await sleep(4000);
    const m = await p.evaluate(() => ({
      top: Math.round(document.querySelector('#loginPage').getBoundingClientRect().top),
      // Was liegt ganz oben an sechs Stellen? Alles muss zur Anmeldeseite gehören.
      foreign: [0.05, 0.5, 0.95].flatMap((x) => [10, 60].map((y) => document.elementFromPoint(innerWidth * x, y)))
        .filter((n) => !n?.closest('#loginPage'))
        .map((n) => `${n?.tagName}.${String(n?.className).slice(0, 60)}`)
    }));
    const shown = await headers(p);
    check(`${label}: Anmeldeseite ohne Kopfleiste`, shown === 0 && m.top <= 0 && m.foreign.length === 0, `${shown} Leiste(n), Seite ab ${m.top} px ${m.foreign.join(' ')}`);

    if (!(await p.isVisible('#txtManualName'))) await p.click('#loginPage .btnManual');
    await p.fill('#txtManualName', 'admin');
    await p.fill('#txtManualPassword', 'Admin-Test-Passwort-1');
    await p.click('#loginPage .manualLoginForm button[type=submit]');
    await p.waitForFunction(() => !location.hash.includes('login'), null, { timeout: 30000 });
    await sleep(5000);
    const home = await headers(p);
    check(`${label}: nach dem Anmelden ist die Kopfleiste da`, home > 0, `${home} Leiste(n) auf ${await p.evaluate(() => location.hash)}`);
    await p.goto(`${JF}/web/index.html#/dashboard`);
    await sleep(4000);
    const dashboard = await headers(p);
    check(`${label}: auch im Dashboard`, dashboard > 0, `${dashboard} Leiste(n)`);
    await context.close();
  }
} catch (e) {
  check('Kopfleiste', false, `Abbruch: ${String(e.message).split('\n')[0].slice(0, 300)}`);
} finally {
  await browser.close();
}
log(`\n**Kopfleiste: ${failed === 0 ? 'alle bestanden' : `${failed} fehlgeschlagen`}.**`);
process.exit(failed === 0 ? 0 : 1);
