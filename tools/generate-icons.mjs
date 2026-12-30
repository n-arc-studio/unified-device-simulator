// #93: assets/brand/app-icon.svg (単一の正典) から、アイコンが必要とされる全形式・全サイズを生成する。
// 使い方:  node tools/generate-icons.mjs
// 依存:    sharp, png-to-ico  (tools/package.json の devDependencies)
// CI は生成後に git diff --exit-code を実行し、チェックイン済みの成果物が正典と一致することを検証する。
import { readFileSync, writeFileSync, rmSync, mkdirSync, existsSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';
import pngToIco from 'png-to-ico';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const src = readFileSync(join(root, 'assets/brand/app-icon.svg'), 'utf8');

// 32px 以下ではデバイスのステータス点 (#led) が 1px 未満でノイズになるため除去して描画する。
const withoutLed = src.replace(/<circle id="led"[^>]*\/>/, '');

const renderPng = async (size, stripLed) => {
  const svg = stripLed && size <= 32 ? withoutLed : src;
  return sharp(Buffer.from(svg), { density: (96 * size) / 512 })
    .resize(size, size)
    .png()
    .toBuffer();
};

const emit = async (relPath, buf) => {
  const p = join(root, relPath);
  mkdirSync(dirname(p), { recursive: true });
  writeFileSync(p, buf);
  console.log(`generated ${relPath} (${buf.length} bytes)`);
};

const ico = async (relPath, sizes) => {
  const pngs = await Promise.all(sizes.map((s) => renderPng(s, true)));
  await emit(relPath, await pngToIco(pngs));
};

// exe / MSI / ショートカット (#93 完了条件: Windows アプリ用全サイズを 1 ファイルに同梱)
await ico('assets/brand/app.ico', [16, 24, 32, 48, 64, 128, 256]);
// Web favicon (raster フォールバック)
await ico('frontend/public/favicon.ico', [16, 32, 48]);
// タブ・ホーム画面
await emit('frontend/public/apple-touch-icon.png', await renderPng(180, false));
// PWA マニフェスト (any maskable: 塗りのバッジなのでマスクで欠けても背景が途切れない)
await emit('frontend/public/icons/icon-192.png', await renderPng(192, false));
await emit('frontend/public/icons/icon-512.png', await renderPng(512, false));
// NuGet Gallery (PackageIcon: 128px 以上、透過なし推奨。SVG 由来なので常に無透過)
await emit('assets/brand/app-icon.png', await renderPng(256, false));

// Web 用の favicon.svg は正典 SVG そのまま (パスは Vite テンプレート由来の既存を維持)。
const favicon = src.replace(/^<\?xml[^>]*\?>\r?\n/, '');
const fpath = join(root, 'frontend/public/favicon.svg');
if (!existsSync(fpath) || readFileSync(fpath, 'utf8') !== favicon) {
  writeFileSync(fpath, favicon);
  console.log('generated frontend/public/favicon.svg');
}
