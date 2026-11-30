// ============================================================
//  scripts/pack-standalone.js
//  Packs node.exe + backend JS + node_modules into desktop-app/payload.zip
// ============================================================
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const OUT_ZIP = path.join(ROOT, 'desktop-app', 'payload.zip');
const OUT_VERSION = path.join(ROOT, 'desktop-app', 'payload.version');

const BACKEND_FILES = [
  'package.json',
  'guiBridge.js',
  'whatsapp.js',
  'emailReader.js',
  'emailFilter.js',
  'configStore.js',
  'config.js',
  'db.js',
  'index.js',
];

const SKIP_DIRS = new Set(['test', 'tests', '__tests__', 'example', 'examples', 'docs', '.github']);
const SKIP_EXTS = new Set(['.md', '.markdown', '.map', '.d.ts', '.ts', '.mts', '.cts']);

function copyFilteredNodeModules(src, dest) {
  fs.mkdirSync(dest, { recursive: true });
  for (const entry of fs.readdirSync(src, { withFileTypes: true })) {
    const srcPath = path.join(src, entry.name);
    const destPath = path.join(dest, entry.name);

    if (entry.isDirectory()) {
      if (SKIP_DIRS.has(entry.name.toLowerCase())) continue;
      copyFilteredNodeModules(srcPath, destPath);
    } else if (entry.isFile()) {
      const lower = entry.name.toLowerCase();
      if (lower.endsWith('.d.ts') || SKIP_EXTS.has(path.extname(lower))) continue;
      fs.copyFileSync(srcPath, destPath);
    }
  }
}

const hash = crypto.createHash('sha256');
hash.update(`node:${process.version}\n`);
for (const file of BACKEND_FILES) {
  hash.update(file);
  hash.update(fs.readFileSync(path.join(ROOT, file)));
}
const lockPath = path.join(ROOT, 'package-lock.json');
if (fs.existsSync(lockPath)) {
  hash.update(fs.readFileSync(lockPath));
}
const versionStamp = hash.digest('hex').slice(0, 16);

const stageDir = fs.mkdtempSync(path.join(os.tmpdir(), 'wa-bot-stage-'));
try {
  // 1. Copy node.exe
  fs.copyFileSync(process.execPath, path.join(stageDir, 'node.exe'));

  // 2. Copy backend source files
  for (const file of BACKEND_FILES) {
    fs.copyFileSync(path.join(ROOT, file), path.join(stageDir, file));
  }

  // 3. Copy pruned node_modules
  copyFilteredNodeModules(path.join(ROOT, 'node_modules'), path.join(stageDir, 'node_modules'));

  // 4. Zip with .NET ZipFile (fast, standard zip)
  if (fs.existsSync(OUT_ZIP)) fs.unlinkSync(OUT_ZIP);
  const psScript = [
    'Add-Type -AssemblyName System.IO.Compression.FileSystem;',
    `[System.IO.Compression.ZipFile]::CreateFromDirectory('${stageDir.replace(/'/g, "''")}', '${OUT_ZIP.replace(/'/g, "''")}', [System.IO.Compression.CompressionLevel]::Optimal, $false)`
  ].join(' ');

  execFileSync('powershell.exe', ['-NoProfile', '-Command', psScript], { stdio: 'inherit' });
  fs.writeFileSync(OUT_VERSION, `${versionStamp}\n`, 'utf8');

  const sizeMb = (fs.statSync(OUT_ZIP).size / (1024 * 1024)).toFixed(1);
  console.log(`Packed ${OUT_ZIP} (${sizeMb} MB, version=${versionStamp})`);
} finally {
  fs.rmSync(stageDir, { recursive: true, force: true });
}
