import { copyFile, mkdir, readFile, readdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const destination = path.join(root, 'public', 'pyodide');
await mkdir(destination, { recursive: true });
const runtimeFiles = ['pyodide.mjs', 'pyodide.asm.mjs', 'pyodide.asm.wasm', 'python_stdlib.zip', 'pyodide-lock.json'];
for (const file of runtimeFiles) {
  await copyFile(path.join(root, 'node_modules', 'pyodide', file), path.join(destination, file));
}
const licenses = path.join(root, 'public', 'licenses');
await mkdir(licenses, { recursive: true });
await copyFile(path.join(root, 'node_modules', 'monaco-editor', 'LICENSE'), path.join(licenses, 'MONACO-LICENSE.txt'));
await copyFile(path.join(root, 'node_modules', 'monaco-editor', 'ThirdPartyNotices.txt'), path.join(licenses, 'MONACO-THIRD-PARTY-NOTICES.txt'));
await copyFile(path.join(root, 'node_modules', 'dompurify', 'LICENSE'), path.join(licenses, 'DOMPURIFY-LICENSE.txt'));
await copyFile(path.join(root, 'node_modules', 'dompurify', 'LICENSE-MPL'), path.join(licenses, 'DOMPURIFY-LICENSE-MPL.txt'));
await copyFile(path.join(root, 'node_modules', 'marked', 'LICENSE.md'), path.join(licenses, 'MARKED-LICENSE.txt'));
for (const file of await readdir(path.join(root, 'licenses'))) {
  await copyFile(path.join(root, 'licenses', file), path.join(licenses, file));
}
const specification = JSON.parse(await readFile(path.join(root, 'package.json'), 'utf8'));
console.log(`Prepared offline Pyodide ${specification.dependencies.pyodide}: ${runtimeFiles.length} runtime files.`);
