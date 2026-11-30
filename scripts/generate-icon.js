// ============================================================
//  scripts/generate-icon.js  —  Generates desktop-app/app.ico
// ============================================================
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const OUT_ICO = path.join(ROOT, 'desktop-app', 'app.ico');

const SIZE = 64;
const rgba = Buffer.alloc(SIZE * SIZE * 4);

function setPixel(x, y, r, g, b, a = 255) {
  if (x < 0 || x >= SIZE || y < 0 || y >= SIZE) return;
  const idx = (y * SIZE + x) * 4;
  rgba[idx] = r;
  rgba[idx + 1] = g;
  rgba[idx + 2] = b;
  rgba[idx + 3] = a;
}

function distToSegment(px, py, x1, y1, x2, y2) {
  const dx = x2 - x1;
  const dy = y2 - y1;
  const lenSq = dx * dx + dy * dy;
  if (lenSq === 0) return Math.hypot(px - x1, py - y1);
  const t = Math.max(0, Math.min(1, ((px - x1) * dx + (py - y1) * dy) / lenSq));
  return Math.hypot(px - (x1 + t * dx), py - (y1 + t * dy));
}

// 1. Draw rounded square background (#128C7E -> #25D366 gradient)
const pad = 3;
const radius = 14;
for (let y = 0; y < SIZE; y++) {
  for (let x = 0; x < SIZE; x++) {
    const cx = Math.max(pad + radius, Math.min(SIZE - 1 - pad - radius, x));
    const cy = Math.max(pad + radius, Math.min(SIZE - 1 - pad - radius, y));
    const d = Math.hypot(x - cx, y - cy);
    if (d <= radius) {
      const t = (x + y) / (2 * SIZE);
      const r = Math.round(18 + (37 - 18) * t);
      const g = Math.round(140 + (211 - 140) * t);
      const b = Math.round(126 + (102 - 126) * t);
      const alpha = d > radius - 1 ? Math.round((radius - d) * 255) : 255;
      setPixel(x, y, r, g, b, Math.max(0, Math.min(255, alpha)));
    }
  }
}

// 2. Draw crisp white envelope body
const envLeft = 14;
const envRight = 49;
const envTop = 20;
const envBottom = 44;

for (let y = envTop; y <= envBottom; y++) {
  for (let x = envLeft; x <= envRight; x++) {
    // Rounded corners on envelope
    const corner =
      (x === envLeft || x === envRight) && (y === envTop || y === envBottom);
    if (!corner) {
      setPixel(x, y, 255, 255, 255, 255);
    }
  }
}

// 3. Draw envelope V-flap lines in emerald teal
const midX = (envLeft + envRight) / 2;
const midY = 34;
for (let y = envTop; y <= envBottom; y++) {
  for (let x = envLeft; x <= envRight; x++) {
    const d1 = distToSegment(x, y, envLeft + 1, envTop + 1, midX, midY);
    const d2 = distToSegment(x, y, envRight - 1, envTop + 1, midX, midY);
    if (Math.min(d1, d2) < 1.35) {
      setPixel(x, y, 18, 140, 126, 255);
    }
  }
}

// Encode PNG
const crcTable = new Uint32Array(256);
for (let n = 0; n < 256; n++) {
  let c = n;
  for (let k = 0; k < 8; k++) {
    c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  }
  crcTable[n] = c >>> 0;
}

function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    c = crcTable[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  }
  return (c ^ 0xffffffff) >>> 0;
}

function pngChunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const typeBuf = Buffer.from(type, 'ascii');
  const crcBuf = Buffer.alloc(4);
  crcBuf.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])), 0);
  return Buffer.concat([len, typeBuf, data, crcBuf]);
}

const ihdr = Buffer.alloc(13);
ihdr.writeUInt32BE(SIZE, 0);
ihdr.writeUInt32BE(SIZE, 4);
ihdr[8] = 8; // bit depth
ihdr[9] = 6; // RGBA
ihdr[10] = 0;
ihdr[11] = 0;
ihdr[12] = 0;

const rawScanlines = Buffer.alloc(SIZE * (1 + SIZE * 4));
for (let y = 0; y < SIZE; y++) {
  const rowStart = y * (1 + SIZE * 4);
  rawScanlines[rowStart] = 0; // filter type 0
  rgba.copy(rawScanlines, rowStart + 1, y * SIZE * 4, (y + 1) * SIZE * 4);
}
const idat = zlib.deflateSync(rawScanlines);

const png = Buffer.concat([
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
  pngChunk('IHDR', ihdr),
  pngChunk('IDAT', idat),
  pngChunk('IEND', Buffer.alloc(0)),
]);

// Wrap PNG inside a Windows .ico container
const icoHeader = Buffer.alloc(22);
icoHeader.writeUInt16LE(0, 0); // reserved
icoHeader.writeUInt16LE(1, 2); // type = 1 (icon)
icoHeader.writeUInt16LE(1, 4); // image count = 1
icoHeader[6] = SIZE;           // width
icoHeader[7] = SIZE;           // height
icoHeader[8] = 0;              // color count
icoHeader[9] = 0;              // reserved
icoHeader.writeUInt16LE(1, 10); // planes
icoHeader.writeUInt16LE(32, 12); // bpp
icoHeader.writeUInt32LE(png.length, 14); // bytes in res
icoHeader.writeUInt32LE(22, 18); // offset of image data

fs.mkdirSync(path.dirname(OUT_ICO), { recursive: true });
fs.writeFileSync(OUT_ICO, Buffer.concat([icoHeader, png]));
console.log(`Generated ${OUT_ICO} (${png.length + 22} bytes)`);
