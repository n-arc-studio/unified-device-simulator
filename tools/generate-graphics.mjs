// docs 用のベクター画像（hero / architecture）を生成する。
//   node tools/generate-graphics.mjs
// 生成先: images/（.gitignore 対象。CI の docs ジョブが Pages ビルド前に実行する）
import { mkdir, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const outDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', 'images');
await mkdir(outDir, { recursive: true });

const FONT = "'Segoe UI','Hiragino Sans','Meiryo',sans-serif";
const MONO = "Consolas,'Courier New',monospace";

const hero = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 300" width="1200" height="300" role="img" aria-label="Unified Device Simulator">
  <defs>
    <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#0b1220"/>
      <stop offset="45%" stop-color="#10203a"/>
      <stop offset="100%" stop-color="#06231f"/>
    </linearGradient>
    <linearGradient id="accent" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#38bdf8"/>
      <stop offset="55%" stop-color="#22d3ee"/>
      <stop offset="100%" stop-color="#34d399"/>
    </linearGradient>
    <linearGradient id="glow" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0" stop-color="#38bdf8" stop-opacity=".35"/>
      <stop offset="100%" stop-color="#38bdf8" stop-opacity="0"/>
    </linearGradient>
    <pattern id="grid" width="40" height="40" patternUnits="userSpaceOnUse">
      <path d="M40 0H0v40" fill="none" stroke="#1e3a5f" stroke-width=".6" opacity=".55"/>
    </pattern>
  </defs>

  <rect width="1200" height="300" fill="url(#bg)"/>
  <rect width="1200" height="300" fill="url(#grid)"/>
  <rect width="1200" height="120" fill="url(#glow)"/>

  <text x="60" y="96" font-family="${FONT}" font-size="46" font-weight="700" fill="#f1f5f9">Unified Device Simulator</text>
  <text x="62" y="134" font-family="${FONT}" font-size="19" fill="#94a3b8">マルチプロトコル産業デバイスシミュレータ &#183; 1 プロセスで複数機種を同時起動</text>

  <g font-family="${FONT}" font-size="15" font-weight="600">
    <g>
      <rect x="62" y="166" width="150" height="38" rx="19" fill="#0f2f4a" stroke="#38bdf8" stroke-width="1.4"/>
      <circle cx="84" cy="185" r="5" fill="#38bdf8"/>
      <text x="98" y="190" fill="#bae6fd">三菱 MC</text>
    </g>
    <g>
      <rect x="224" y="166" width="164" height="38" rx="19" fill="#123024" stroke="#34d399" stroke-width="1.4"/>
      <circle cx="246" cy="185" r="5" fill="#34d399"/>
      <text x="260" y="190" fill="#a7f3d0">オムロン FINS</text>
    </g>
    <g>
      <rect x="400" y="166" width="196" height="38" rx="19" fill="#2a1f38" stroke="#a78bfa" stroke-width="1.4"/>
      <circle cx="422" cy="185" r="5" fill="#a78bfa"/>
      <text x="436" y="190" fill="#ddd6fe">キーエンス SLMP</text>
    </g>
    <g>
      <rect x="608" y="166" width="164" height="38" rx="19" fill="#3a2418" stroke="#fb923c" stroke-width="1.4"/>
      <circle cx="630" cy="185" r="5" fill="#fb923c"/>
      <text x="644" y="190" fill="#fed7aa">Modbus TCP</text>
    </g>
  </g>

  <g fill="none" stroke="url(#accent)" stroke-width="2.6" stroke-linecap="round" opacity=".9">
    <path d="M860 120 q22 -46 44 0 t44 0 t44 0 t44 0 t44 0"/>
    <path d="M860 176 h26 v-26 h26 v26 h26 v-26 h26 v26 h26 v-26 h26 v26 h26 v-26 h26"/>
    <path d="M860 222 q11 -30 22 0 t22 22 t22 -34 t22 12 t22 -18 t22 26 t22 -8 t22 0"/>
  </g>
  <g font-family="${MONO}" font-size="12" fill="#475569">
    <text x="860" y="104">D100 = sine</text>
    <text x="860" y="160">M0 = toggle</text>
    <text x="860" y="206">D101 = increment</text>
  </g>

  <rect x="0" y="296" width="1200" height="4" fill="url(#accent)"/>
</svg>
`;

// アーキテクチャ図（landing / DocFX 共用）。Full HD 1920x1080 の 16:9。
// 配色はブランドトークン（ink / line / accent）と landing/src/styles.css を揃える。
const architecture = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1920 1080" width="1920" height="1080" role="img" aria-label="Unified Device Simulator アーキテクチャ図">
  <defs>
    <pattern id="grid" width="48" height="48" patternUnits="userSpaceOnUse">
      <path d="M48 0H0v48" fill="none" stroke="#122033" stroke-width="1"/>
    </pattern>
    <marker id="a" viewBox="0 0 12 12" refX="10" refY="6" markerWidth="9" markerHeight="9" orient="auto-start-reverse">
      <path d="M0 0 12 6 0 12z" fill="#64748b"/>
    </marker>
    <marker id="ab" viewBox="0 0 12 12" refX="10" refY="6" markerWidth="9" markerHeight="9" orient="auto-start-reverse">
      <path d="M0 0 12 6 0 12z" fill="#22d3ee"/>
    </marker>
    <marker id="av" viewBox="0 0 12 12" refX="10" refY="6" markerWidth="9" markerHeight="9" orient="auto-start-reverse">
      <path d="M0 0 12 6 0 12z" fill="#a78bfa"/>
    </marker>
    <linearGradient id="titleBar" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#22d3ee"/>
      <stop offset="1" stop-color="#34d399"/>
    </linearGradient>
  </defs>
  <style>
    .t { font-family: ${FONT}; }
    .h1 { font-size: 44px; font-weight: 700; fill: #f1f5f9; }
    .lead { font-size: 22px; fill: #94a3b8; }
    .h { font-size: 25px; font-weight: 700; fill: #e2e8f0; }
    .s { font-size: 19px; fill: #a8b4c4; }
    .m { font-family: ${MONO}; font-size: 17px; fill: #67e8f9; }
    .lbl { font-size: 18px; fill: #8b9cb0; font-weight: 600; }
    .box { fill: #0f172a; stroke: #2a3541; stroke-width: 2; }
    .zone { fill: #0b1526; stroke: #1e3a5f; stroke-width: 2; }
  </style>

  <rect width="1920" height="1080" fill="#07090c"/>
  <rect width="1920" height="1080" fill="url(#grid)"/>
  <rect x="0" y="0" width="1920" height="6" fill="url(#titleBar)"/>

  <g class="t">
    <text x="90" y="96" class="h1">アーキテクチャ</text>
    <text x="90" y="136" class="lead">複数の産業プロトコルを 1 プロセスで同時起動し、Web GUI・REST API・OPC UA の三面から読み書きする</text>
  </g>

  <!-- 左: 接続側（x 90..490）。SCADA を最下段に置き、OPC UA 線を他の経路と交差させない -->
  <g class="t">
    <rect x="90" y="210" width="400" height="180" rx="14" class="box" stroke="#22d3ee"/>
    <text x="118" y="256" class="h">ブラウザ</text>
    <text x="118" y="292" class="s">Web GUI（React SPA）</text>
    <text x="118" y="322" class="s">ダッシュボード / 監視 / クライアント / ログ</text>
    <text x="118" y="360" class="m">http://host:5080 &#183; SignalR</text>

    <rect x="90" y="430" width="400" height="150" rx="14" class="box" stroke="#38bdf8"/>
    <text x="118" y="476" class="h">CI / スクリプト</text>
    <text x="118" y="512" class="s">curl・pytest・n8n から REST API を直接操作</text>
    <text x="118" y="550" class="m">GET /openapi/v1.json</text>

    <rect x="90" y="620" width="400" height="150" rx="14" class="box" stroke="#34d399"/>
    <text x="118" y="666" class="h">テストコード</text>
    <text x="118" y="702" class="s">NuGet 参照でインプロセス起動</text>
    <text x="118" y="740" class="m">dotnet add package UnifiedDeviceSimulator</text>

    <rect x="90" y="810" width="400" height="180" rx="14" class="box" stroke="#a78bfa"/>
    <text x="118" y="856" class="h">上位システム / SCADA</text>
    <text x="118" y="892" class="s">OPC UA クライアント・HMI・MES</text>
    <text x="118" y="922" class="s">購読 / 書き込み / 履歴収集</text>
    <text x="118" y="960" class="m">opc.tcp://host:4840</text>
  </g>

  <!-- 中央: 1 プロセス（x 650..1290） -->
  <g class="t">
    <rect x="650" y="210" width="640" height="780" rx="18" class="zone"/>
    <text x="686" y="262" class="h" font-size="28">Unified Device Simulator</text>
    <text x="686" y="296" class="lbl">単一の .NET プロセス（Web ホスト + OPC UA ノード）</text>

    <rect x="690" y="320" width="560" height="96" rx="12" class="box"/>
    <text x="714" y="360" class="h">Web GUI / REST API / SignalR</text>
    <text x="714" y="392" class="s">SPA 配信 &#183; OpenAPI &#183; Identity 認証 / ロール / 監査</text>

    <rect x="690" y="446" width="560" height="96" rx="12" class="box"/>
    <text x="714" y="486" class="h">SimulatorManager</text>
    <text x="714" y="518" class="s">シミュレータの起動 / 停止 / 統計 / スナップショット</text>

    <rect x="690" y="572" width="560" height="96" rx="12" class="box"/>
    <text x="714" y="612" class="h">DynamicValueEngine</text>
    <text x="714" y="644" class="s">sine / increment / random / toggle / sequence</text>

    <rect x="690" y="698" width="268" height="96" rx="12" class="box" stroke="#a78bfa"/>
    <text x="710" y="738" class="h" font-size="21">OPC UA 公開</text>
    <text x="710" y="768" class="s">OPC 30000 / PLCopen</text>

    <rect x="970" y="698" width="280" height="96" rx="12" class="box" stroke="#34d399"/>
    <text x="990" y="738" class="h" font-size="21">SQLite + EF Core</text>
    <text x="990" y="768" class="s">設定 / 構成 / ユーザー / 監査</text>

    <rect x="690" y="824" width="560" height="110" rx="12" class="box"/>
    <text x="714" y="862" class="h">TCP &#215; UDP 並行リッスン</text>
    <text x="714" y="892" class="s">FINS は UDP 非接続 / Modbus &#183; MC &#183; SLMP は TCP</text>
    <text x="714" y="922" class="lbl">Docker イメージは Web + OPC UA を同梱（ghcr.io）</text>
  </g>

  <!-- 右: デバイス側（x 1430..1830） -->
  <g class="t">
    <rect x="1430" y="210" width="400" height="168" rx="14" class="box" stroke="#38bdf8"/>
    <text x="1458" y="256" class="h">三菱 PLC</text>
    <text x="1458" y="292" class="s">MC Protocol（Q / iQ-R / iQ-F / QnA）</text>
    <text x="1458" y="330" class="m">TCP : 5000</text>

    <rect x="1430" y="402" width="400" height="168" rx="14" class="box" stroke="#34d399"/>
    <text x="1458" y="448" class="h">オムロン PLC</text>
    <text x="1458" y="484" class="s">FINS（CP / CJ / CS）</text>
    <text x="1458" y="522" class="m">TCP / UDP : 9600</text>

    <rect x="1430" y="594" width="400" height="168" rx="14" class="box" stroke="#a78bfa"/>
    <text x="1458" y="640" class="h">キーエンス KV</text>
    <text x="1458" y="676" class="s">SLMP（3E1 / 4E1）</text>
    <text x="1458" y="714" class="m">TCP : 5001</text>

    <rect x="1430" y="786" width="400" height="168" rx="14" class="box" stroke="#fb923c"/>
    <text x="1458" y="832" class="h">Modbus 機器</text>
    <text x="1458" y="868" class="s">Modbus TCP（クライアント / サーバ）</text>
    <text x="1458" y="906" class="m">TCP : 502</text>
  </g>

  <!-- 接続線: 左 -> 中央（各々が別の高さで中央エッジ x=650 に入る） -->
  <g fill="none" stroke="#64748b" stroke-width="2.4" marker-end="url(#a)">
    <path d="M490 300 C 570 300 580 360 650 360"/>
    <path d="M490 505 C 570 505 580 392 650 392"/>
  </g>
  <path d="M490 695 C 580 695 590 494 650 494" fill="none" stroke="#64748b" stroke-width="2.4" stroke-dasharray="8 6" marker-end="url(#a)"/>
  <g class="t lbl">
    <text x="500" y="288">HTTP / SignalR</text>
    <text x="500" y="493">HTTP / REST</text>
    <text x="500" y="683">NuGet 参照</text>
  </g>

  <!-- 接続線: OPC UA ノースバウンド（左下 SCADA <-> 中央の OPC UA 公開。双方向） -->
  <path d="M490 870 C 575 870 570 770 650 746" fill="none" stroke="#a78bfa" stroke-width="2.6" marker-end="url(#av)" marker-start="url(#av)"/>
  <text x="570" y="838" class="t lbl" fill="#a78bfa" text-anchor="middle">OPC UA 購読 / 書き込み</text>

  <!-- 接続線: 中央 -> デバイス（x=1360 のバスに集約） -->
  <g fill="none" stroke="#22d3ee" stroke-width="2.6">
    <path d="M1290 560 H1360"/>
    <path d="M1360 294 V870"/>
  </g>
  <circle cx="1360" cy="560" r="6" fill="#22d3ee"/>
  <g fill="none" stroke="#22d3ee" stroke-width="2.6" marker-end="url(#ab)">
    <path d="M1360 294 H1424"/>
    <path d="M1360 486 H1424"/>
    <path d="M1360 678 H1424"/>
    <path d="M1360 870 H1424"/>
  </g>
  <g class="t lbl">
    <text x="1380" y="276">MC</text>
    <text x="1380" y="468">FINS</text>
    <text x="1380" y="660">SLMP</text>
    <text x="1380" y="852">Modbus</text>
  </g>

  <!-- 凡例 -->
  <g class="t">
    <rect x="90" y="1014" width="1740" height="1" fill="#1e3a5f"/>
    <text x="90" y="1042" class="lbl">OPC UA はシミュレータではなくノースバウンドレイヤ（既定 :4840）。設定はすべて SQLite に永続化され、ヘッドレス（設定 JSON + REST）でも同一構成を再現できる。</text>
    <text x="90" y="1068" class="lbl">デバイス側の線は実クライアントフレーム（MC / FINS / SLMP / Modbus TCP）そのもの。実機と置き換えても同一の手順で接続できる。</text>
  </g>
</svg>
`;

await writeFile(path.join(outDir, 'hero.svg'), hero, 'utf8');
await writeFile(path.join(outDir, 'architecture.svg'), architecture, 'utf8');
console.log(`generated: ${outDir}/hero.svg, architecture.svg`);
