// Assembles the project site into site/dist for Vercel (Root Directory: site).
//
// The screenshots and the icon are copied from where the app keeps them
// rather than kept here too: scripts\Snapshot.ps1 regenerates docs/screenshots,
// and a second copy would go stale the first time it did. Vercel's build sees
// the whole repository, so reaching outside the root directory works there as
// it does locally.

import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const SITE = dirname(fileURLToPath(import.meta.url));
const ROOT = join(SITE, '..');
const OUT = join(SITE, 'dist');
const SHOTS = join(ROOT, 'docs', 'screenshots');
const ICON = join(ROOT, 'src', 'SpeedMeter.App', 'Assets', 'app-icon.svg');
// The repository's social card doubles as the page's link preview (og:image).
const CARD = join(ROOT, 'docs', 'social-preview.png');

for (const need of [SHOTS, ICON, CARD]) {
  if (!existsSync(need)) {
    console.error(`Missing ${need}; the site would render with broken images.`);
    process.exit(1);
  }
}

rmSync(OUT, { recursive: true, force: true });
mkdirSync(OUT, { recursive: true });
for (const f of ['styles.css', 'site.js']) cpSync(join(SITE, f), join(OUT, f));
cpSync(ICON, join(OUT, 'favicon.svg'));
cpSync(CARD, join(OUT, 'social-preview.png'));
cpSync(SHOTS, join(OUT, 'screenshots'), { recursive: true });
// The footer names the latest version, from the one place the app's is set.
const version = readFileSync(join(ROOT, 'Directory.Build.props'), 'utf8').match(/<Version>([\d.]+)<\/Version>/)?.[1];
if (!version) {
  console.error('No <Version> in Directory.Build.props for the footer.');
  process.exit(1);
}
writeFileSync(join(OUT, 'index.html'), readFileSync(join(SITE, 'index.html'), 'utf8').replace('{{VERSION}}', version));
console.log(`site built into ${OUT}`);
