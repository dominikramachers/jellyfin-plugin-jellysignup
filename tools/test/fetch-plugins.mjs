// Lädt die Plugins, mit denen JellySignup zusammenspielen muss, in den Plugin-Ordner des Testservers.
import { writeFileSync, mkdirSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';

const target = process.argv[2];
const wanted = [
  ['SleekFin', 'https://raw.githubusercontent.com/varunaditya-plus/SleekFin/main/manifest.json'],
  ['File Transformation', 'https://www.iamparadox.dev/jellyfin/plugins/manifest.json'],
  ['Payment Tracker', 'https://raw.githubusercontent.com/dominikramachers/jellyfin-plugin-payment-tracker/main/manifest.json']
];
const num = (v) => v.split('.').map((x) => x.padStart(6, '0')).join('.');

for (const [name, url] of wanted) {
  try {
    const manifest = await (await fetch(url)).json();
    const plugin = manifest.find((p) => p.name === name);
    const version = plugin.versions
      .filter((v) => v.targetAbi.startsWith('12.') && num(v.targetAbi) <= num('12.4.0.0'))
      .sort((a, b) => num(b.version).localeCompare(num(a.version)))[0];
    const zip = join(target, '..', name.replace(/ /g, '') + '.zip');
    writeFileSync(zip, Buffer.from(await (await fetch(version.sourceUrl)).arrayBuffer()));
    const dir = join(target, `${name}_${version.version}`);
    mkdirSync(dir, { recursive: true });
    execFileSync('unzip', ['-oq', zip, '-d', dir]);
    console.log(`Testserver mit ${name} ${version.version}`);
  } catch (e) {
    console.log(`⚠️ ${name} konnte nicht geladen werden: ${e.message}`);
  }
}
