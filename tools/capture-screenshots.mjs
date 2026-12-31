// Web GUI のスクリーンショットを images/ に生成する。
//   node tools/capture-screenshots.mjs
//
// 一時的な Web ホスト（専用ポート + 使い捨て DB）を起動し、ダッシュボードを
// 「見栄えする状態」（4 プロトコル稼働 + 値の自動変化 + 通信量）にしてから撮影する。
// 生成物は images/（.gitignore 対象）。CI の docs ジョブでは実行しない
// （ブラウザと .NET SDK が必要なため、画像は手元生成 or キャッシュ）。
import { spawn } from 'node:child_process';
import { mkdir } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const outDir = path.join(root, 'images');
const port = Number(process.env.UDS_SHOT_PORT ?? 5199);
const base = `http://127.0.0.1:${port}`;
const user = process.env.UDS_SHOT_USER ?? 'admin';
const pass = process.env.UDS_SHOT_PASSWORD ?? 'Screenshot-Pass-1';
const dbPath = path.join(os.tmpdir(), `uds-shots-${process.pid}.db`);

await mkdir(outDir, { recursive: true });

const host = spawn('dotnet', [
  'run', '--project', 'src/UnifiedDeviceSimulator.Web', '--configuration', 'Release', '--',
  '--port', String(port), '--bind', 'localhost', '--db', dbPath,
], { cwd: root, env: { ...process.env, UDS_ADMIN_USER: user, UDS_ADMIN_PASSWORD: pass }, stdio: ['ignore', 'pipe', 'pipe'] });

let hostLog = '';
host.stdout.on('data', (d) => { hostLog += d; });
host.stderr.on('data', (d) => { hostLog += d; });

const stop = () => { host.kill(); };
process.on('exit', stop);

async function waitReady(timeoutMs = 180_000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    try {
      const r = await fetch(`${base}/api/health`);
      if (r.ok) return;
    } catch { /* まだ起動前 */ }
    await new Promise((r) => setTimeout(r, 1500));
  }
  throw new Error(`Web ホストが起動しません:\n${hostLog.slice(-2000)}`);
}

let cookie = '';
async function api(method, url, body) {
  const r = await fetch(base + url, {
    method,
    headers: { 'Content-Type': 'application/json', ...(cookie ? { Cookie: cookie } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  const setCookie = r.headers.getSetCookie?.() ?? [];
  if (setCookie.length) cookie = setCookie.map((c) => c.split(';')[0]).join('; ');
  const text = await r.text();
  if (!r.ok) throw new Error(`${method} ${url} -> ${r.status} ${text.slice(0, 200)}`);
  return text ? JSON.parse(text) : null;
}

async function seed() {
  await api('POST', '/api/auth/login', { userName: user, password: pass });

  // 4 プロトコルを起動
  await api('POST', '/api/simulators', { protocol: 'mitsubishi', series: 'QJ71E71_Binary_Station1', tcp: 5000 });
  await api('POST', '/api/simulators', { protocol: 'omron', tcp: 9600, udp: 9600 });
  await api('POST', '/api/simulators', { protocol: 'keyence', tcp: 5001 });
  // Modbus の標準ポート 502 は特権ポート（Linux では root でないとバインドできない）ため、
  // CI の GitHub Runner ではバインドに失敗する。撮影は非特権ポートを使う。
  await api('POST', '/api/simulators', { protocol: 'modbus', tcp: 5020 });

  const list = await api('GET', '/api/simulators');
  const mitsubishi = list.find((s) => s.protocol === 'mitsubishi');

  // 値の自動変化（トレンドグラフが綺麗に出る組み合わせ）
  await api('PUT', `/api/dynamics/${mitsubishi.id}`, [
    { id: 'sine-D100', type: 'D', address: 100, mode: 'sine', intervalMs: 400, min: 0, max: 4095, periodMs: 9000, format: 'ushort', enabled: true },
    { id: 'inc-D101', type: 'D', address: 101, mode: 'increment', intervalMs: 600, step: 1, min: 0, max: 65535, wrap: true, format: 'ushort', enabled: true },
    { id: 'rnd-D102', type: 'D', address: 102, mode: 'random', intervalMs: 800, min: 100, max: 9000, format: 'ushort', enabled: true },
    { id: 'tog-M0', type: 'M', address: 0, mode: 'toggle', intervalMs: 1200, enabled: true },
  ]);

  await api('PUT', `/api/devices/${mitsubishi.id}/D/100`, { word: 2048 });
  await api('PUT', `/api/devices/${mitsubishi.id}/D/101`, { word: 1234 });
  const omron = list.find((s) => s.protocol === 'omron');
  await api('PUT', `/api/devices/${omron.id}/DM/100`, { word: 4321 });
}

// 監視行とスループットを積む
async function traffic(rounds = 90) {
  const list = await api('GET', '/api/simulators');
  for (let i = 0; i < rounds; i++) {
    for (const s of list) {
      const dev = s.protocol === 'omron' ? 'DM' : 'D';
      await fetch(`${base}/api/devices/${s.id}/${dev}/100?size=1`, { headers: { Cookie: cookie } }).catch(() => {});
    }
  }
}

const shots = [
  { name: 'screenshot-dashboard.png', nav: 'Dashboard', scrollTop: 0 },
  { name: 'screenshot-monitor.png', nav: 'Dashboard', scrollTop: 620 },
  { name: 'screenshot-client.png', nav: 'Client', scrollTop: 0 },
  { name: 'screenshot-logs.png', nav: 'Logs', scrollTop: 0 },
  { name: 'screenshot-http.png', nav: 'HTTP', scrollTop: 0 },
];

try {
  await waitReady();
  await seed();

  const browser = await chromium.launch();
  // フル HD で撮影する (ドキュメントのサムネイルからクリックで 1:1 相当で開けるように)。
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });

  await page.goto(base, { waitUntil: 'networkidle' });
  await page.locator('input').nth(0).fill(user);
  await page.locator('input').nth(1).fill(pass);
  await page.click('button:has-text("Sign in")');
  await page.waitForTimeout(2500);

  await traffic();

  for (const shot of shots) {
    await page.click(`button:has-text("${shot.nav}")`);
    await page.waitForTimeout(1500);
    // Client は他タブへ切り替えると接続が解かれるため、撮影直前に接続し直す
    if (shot.nav === 'Client') {
      const clientSelects = page.locator('main select');
      await clientSelects.nth(0).selectOption({ index: 1 });
      await page.waitForTimeout(400);
      await page.click('button:has-text("Connect")');
      await page.waitForTimeout(1200);
      await page.click('button:has-text("Read")');
      await page.waitForTimeout(1000);
      await page.evaluate(() => { document.querySelector('main').scrollTop = 0; });
      await page.waitForTimeout(800);
    }
    // Read などで main がスクロールしたままの場合があるため、常に位置を戻してから撮る
    await page.evaluate((top) => { document.querySelector('main').scrollTop = top; }, shot.scrollTop);
    await page.waitForTimeout(shot.scrollTop ? 2500 : 1500);
    await page.screenshot({ path: path.join(outDir, shot.name), scale: 'css', type: 'png' });
    console.log(`captured: ${shot.name}`);
  }

  await browser.close();
} finally {
  stop();
}
