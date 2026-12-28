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
  <text x="62" y="134" font-family="${FONT}" font-size="19" fill="#94a3b8">マルチプロトコル産業デバイスシミュレータ &#183; 1 プロセスで 4 機種を同時起動</text>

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

const architecture = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 460" width="1200" height="460" role="img" aria-label="アーキテクチャ図">
  <defs>
    <marker id="a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
      <path d="M0 0 10 5 0 10z" fill="#64748b"/>
    </marker>
    <marker id="ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
      <path d="M0 0 10 5 0 10z" fill="#38bdf8"/>
    </marker>
  </defs>
  <style>
    .t { font-family: ${FONT}; }
    .h { font-size: 15px; font-weight: 700; fill: #e2e8f0; }
    .s { font-size: 12px; fill: #94a3b8; }
    .lbl { font-size: 11px; fill: #64748b; }
    .box { fill: #0f172a; stroke: #334155; stroke-width: 1.4; rx: 10; }
  </style>

  <rect width="1200" height="460" fill="#080f1c"/>

  <g class="t">
    <rect x="40" y="40" width="230" height="120" class="box" stroke="#7c3aed"/>
    <text x="60" y="70" class="h">上位システム / SCADA</text>
    <text x="60" y="94" class="s">OPC UA クライアント</text>
    <text x="60" y="114" class="s">HMI・MES・履歴 DB</text>
    <text x="60" y="140" class="s">opc.tcp://:4840</text>

    <rect x="40" y="190" width="230" height="120" class="box" stroke="#0ea5e9"/>
    <text x="60" y="220" class="h">開発者・CI</text>
    <text x="60" y="244" class="s">ブラウザ（Web GUI）</text>
    <text x="60" y="264" class="s">curl / pytest / n8n</text>
    <text x="60" y="288" class="s">:5080 HTTP + SignalR</text>

    <rect x="40" y="340" width="230" height="80" class="box" stroke="#22c55e"/>
    <text x="60" y="370" class="h">テストコード</text>
    <text x="60" y="394" class="s">NuGet 参照で in-process 起動</text>
  </g>

  <g class="t">
    <rect x="420" y="40" width="360" height="380" rx="14" fill="#0b1526" stroke="#1e3a5f" stroke-width="1.6"/>
    <text x="444" y="72" class="h" font-size="17">Unified Device Simulator（1 プロセス）</text>

    <rect x="444" y="92" width="312" height="52" class="box"/>
    <text x="460" y="114" class="h">Web GUI / REST API / SignalR</text>
    <text x="460" y="132" class="s">React SPA・OpenAPI・認証 (#72)</text>

    <rect x="444" y="156" width="312" height="52" class="box"/>
    <text x="460" y="178" class="h">SimulatorManager</text>
    <text x="460" y="196" class="s">起動 / 停止 / 統計 / スナップショット</text>

    <rect x="444" y="220" width="312" height="52" class="box"/>
    <text x="460" y="242" class="h">DynamicValueEngine</text>
    <text x="460" y="260" class="s">sine / increment / random / toggle</text>

    <rect x="444" y="284" width="150" height="52" class="box" stroke="#7c3aed"/>
    <text x="458" y="306" class="h">OPC UA 公開</text>
    <text x="458" y="324" class="s">OPC 30000 / PLCopen</text>

    <rect x="606" y="284" width="150" height="52" class="box" stroke="#22c55e"/>
    <text x="620" y="306" class="h">SQLite + EF Core</text>
    <text x="620" y="324" class="s">設定 / 構成 / ユーザー / 監査</text>

    <text x="444" y="368" class="s">TCP と UDP を並行リッスン</text>
    <text x="444" y="390" class="s">Docker イメージは Web + OPC UA を同梱</text>
  </g>

  <g class="t">
    <rect x="930" y="40" width="230" height="80" class="box" stroke="#38bdf8"/>
    <text x="950" y="70" class="h">三菱 PLC</text>
    <text x="950" y="94" class="s">MC Protocol : 5000</text>

    <rect x="930" y="136" width="230" height="80" class="box" stroke="#34d399"/>
    <text x="950" y="166" class="h">オムロン PLC</text>
    <text x="950" y="190" class="s">FINS : 9600 (TCP / UDP)</text>

    <rect x="930" y="232" width="230" height="80" class="box" stroke="#a78bfa"/>
    <text x="950" y="262" class="h">キーエンス KV</text>
    <text x="950" y="286" class="s">SLMP : 5001</text>

    <rect x="930" y="328" width="230" height="80" class="box" stroke="#fb923c"/>
    <text x="950" y="358" class="h">Modbus 機器</text>
    <text x="950" y="382" class="s">Modbus TCP : 502</text>
  </g>

  <g fill="none" stroke="#64748b" stroke-width="1.6" marker-end="url(#a)">
    <path d="M270 100 C 350 100 350 118 444 118"/>
    <path d="M270 250 C 350 250 350 118 444 118"/>
    <path d="M270 380 C 350 380 350 310 444 310" stroke-dasharray="5 4"/>
  </g>
  <g fill="none" stroke="#38bdf8" stroke-width="1.8" marker-end="url(#ab)">
    <path d="M780 310 C 850 310 850 80 930 80"/>
    <path d="M780 310 C 850 310 850 176 930 176"/>
    <path d="M780 310 C 850 310 850 272 930 272"/>
    <path d="M780 310 C 850 310 850 368 930 368"/>
  </g>
  <g class="t lbl">
    <text x="300" y="92">OPC UA 購読 / 書き込み</text>
    <text x="300" y="238">HTTP・SignalR</text>
    <text x="300" y="356">in-process</text>
    <text x="800" y="430">MC / FINS / SLMP / Modbus の実クライアントでそのまま接続可能</text>
  </g>
</svg>
`;

await writeFile(path.join(outDir, 'hero.svg'), hero, 'utf8');
await writeFile(path.join(outDir, 'architecture.svg'), architecture, 'utf8');
console.log(`generated: ${outDir}/hero.svg, architecture.svg`);
