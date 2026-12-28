// The app's version, from the file a release bumps, so the footer names the
// latest release. vercel.json rebuilds the site when that file changes.
import buildProps from '../../../Directory.Build.props?raw';

const version = buildProps.match(/<Version>([^<]+)<\/Version>/)?.[1];
if (!version) throw new Error('No <Version> in Directory.Build.props');

/** The public repository: every outbound link on the page points into it. */
export const REPO = 'https://github.com/naimulnashid/internet-speed-meter-native';

const file = (path: string) => `${REPO}/blob/main/${path}`;

export const SITE = {
  name: 'Internet Speed Meter',
  // The headline of a shared link; the browser tab shows the name alone.
  title: 'Internet Speed Meter: live speed on the Windows taskbar, and a record of it',
  description:
    'A native Windows app that shows live download and upload speed on the taskbar, keeps a permanent ' +
    'history of the connection, and runs a speed test beside what the meter saw.',
  author: 'Md. Naimul Hasan Nashid',
  version: `v${version}`,
};

export const LINKS = {
  repo: REPO,
  // The latest release page, not a file: asset names carry the version.
  download: `${REPO}/releases/latest`,
  releases: `${REPO}/releases`,
  issues: `${REPO}/issues`,
  license: file('LICENSE'),
  security: file('SECURITY.md'),
  setup: `${REPO}#installation-and-getting-started`,
};
