// images/ に不足しているスクリーンショットをプレースホルダ PNG で埋める。
//   node tools/make-placeholder.mjs
//
// 画像はすべて生成物でリポジトリに置かないため、docfx の `images/**` リソース指定は
// 生成前に実行すると壊れる。このスクリプトを先に走らせておけば、
// スクリーンショットを撮れない環境（SDK / ブラウザが無い CI など）でも
// ビルドは成功し、Pages には「未取得」のプレースホルダが出る。
import { mkdir, writeFile, access } from 'node:fs/promises';
import path from 'node:path';
import { deflateSync } from 'node:zlib';
import { fileURLToPath } from 'node:url';

const outDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', 'images');
const width = 1440;
const height = 900;

const names = [
  'screenshot-dashboard.png',
  'screenshot-monitor.png',
  'screenshot-client.png',
  'screenshot-logs.png',
  'screenshot-http.png',
];

const crcTable = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});

function crc32(buf) {
  let c = 0xffffffff;
  for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

function chunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const typeBuf = Buffer.from(type, 'ascii');
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])));
  return Buffer.concat([len, typeBuf, data, crc]);
}

// 背景 #0f172a、中央に #1e293b の枠線だけの 1440x900 PNG
function placeholderPng() {
  const raw = Buffer.alloc(height * (1 + width * 3));
  for (let y = 0; y < height; y++) {
    const row = y * (1 + width * 3);
    raw[row] = 0; // フィルタ: None
    for (let x = 0; x < width; x++) {
      const p = row + 1 + x * 3;
      const border = y < 24 || y >= height - 24 || x < 24 || x >= width - 24;
      const [r, g, b] = border ? [30, 41, 59] : [15, 23, 42];
      raw[p] = r;
      raw[p + 1] = g;
      raw[p + 2] = b;
    }
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8;  // ビット深度
  ihdr[9] = 2;  // カラータイプ: truecolor
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', ihdr),
    chunk('IDAT', deflateSync(raw, { level: 9 })),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

await mkdir(outDir, { recursive: true });
const png = placeholderPng();
let created = 0;
for (const name of names) {
  const target = path.join(outDir, name);
  const exists = await access(target).then(() => true, () => false);
  if (exists) continue;
  await writeFile(target, png);
  created++;
}
console.log(`placeholder: ${created} 件作成（既存 ${names.length - created} 件は維持）`);
