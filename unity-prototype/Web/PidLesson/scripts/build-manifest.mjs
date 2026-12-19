import { createHash } from 'node:crypto';
import { readdir, readFile, stat, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const output = fileURLToPath(new URL('../../../Assets/StreamingAssets/PidLesson/', import.meta.url));
const files = [];
async function inspect(directory) {
  for (const entry of await readdir(directory, { withFileTypes: true })) {
    if (entry.name.endsWith('.meta') || entry.name === 'asset-manifest.json') continue;
    const full = path.join(directory, entry.name);
    if (entry.isDirectory()) await inspect(full);
    else {
      const bytes = await readFile(full);
      files.push({ path: path.relative(output, full).replaceAll('\\', '/'),
        bytes: (await stat(full)).size, sha256: createHash('sha256').update(bytes).digest('hex') });
    }
  }
}
await inspect(output);
files.sort((a, b) => a.path.localeCompare(b.path));
const packageInfo = JSON.parse(await readFile(path.join(root, 'package.json'), 'utf8'));
const manifest = { name: packageInfo.name, dependencies: packageInfo.dependencies,
  totalBytes: files.reduce((sum, file) => sum + file.bytes, 0), files };
await writeFile(path.join(output, 'asset-manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
console.log(`Offline assets: ${files.length} files, ${(manifest.totalBytes / 1024 / 1024).toFixed(2)} MiB.`);
