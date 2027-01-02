import { useEffect, useState } from 'react';
import { docLinks, features, protocols, quickstarts, screenshots } from './data';

const REPO = 'n-arc-studio/unified-device-simulator';
const REPO_URL = `https://github.com/${REPO}`;

/** 配布状況の実値（リリース最新版と NuGet 最新版）。取得失敗時はダッシュ表示。 */
type DistInfo = { release: string | null; nuget: string | null };

function useDistInfo(): DistInfo {
  const [info, setInfo] = useState<DistInfo>({ release: null, nuget: null });
  useEffect(() => {
    let alive = true;
    const getJson = async (url: string) => {
      const res = await fetch(url);
      if (!res.ok) throw new Error(`${url}: ${res.status}`);
      return res.json() as Promise<unknown>;
    };
    (async () => {
      const [release, nuget] = await Promise.allSettled([
        getJson(`https://api.github.com/repos/${REPO}/releases/latest`),
        getJson('https://api.nuget.org/v3-flatcontainer/unifieddevicesimulator/index.json'),
      ]);
      if (!alive) return;
      const next: DistInfo = { release: null, nuget: null };
      if (release.status === 'fulfilled') {
        const r = release.value as { tag_name?: string };
        if (typeof r.tag_name === 'string') next.release = r.tag_name;
      }
      if (nuget.status === 'fulfilled') {
        const n = nuget.value as { versions?: string[] };
        const last = n.versions?.at(-1);
        if (typeof last === 'string') next.nuget = last;
      }
      setInfo(next);
    })();
    return () => {
      alive = false;
    };
  }, []);
  return info;
}

function Nav() {
  return (
    <header className="nav">
      <div className="wrap">
        <a className="brand" href="./">
          <img src="./app-icon.svg" alt="" />
          Unified Device Simulator
        </a>
        <nav>
          <a href="#shots">スクリーンショット</a>
          <a href="#features">機能</a>
          <a href="#quickstart">はじめに</a>
          <a href="#protocols">プロトコル</a>
          <a href="#docs">ドキュメント</a>
          <a href={REPO_URL}>GitHub</a>
        </nav>
      </div>
    </header>
  );
}

function Hero() {
  return (
    <section className="hero">
      <div className="wrap">
        <h1>
          産業デバイスシミュレータを
          <br />
          1 つのプロセスで。
        </h1>
        <p className="lead">
          三菱 MC / オムロン FINS / キーエンス SLMP / Modbus TCP など産業プロトコルを{' '}
          <strong>同時に起動</strong>し、<strong>Web GUI・REST API・OPC UA</strong>{' '}
          から読み書き。実機の代わりに開発・テスト・デモに使えます。
        </p>
        <div className="cta">
          <a className="btn btn-primary" href={`${REPO_URL}/releases/latest`}>
            ⬇ Release をダウンロード
          </a>
          <a className="btn" href={REPO_URL}>
            GitHub リポジトリ
          </a>
          <a className="btn" href="https://www.nuget.org/packages/UnifiedDeviceSimulator/">
            NuGet
          </a>
          <a
            className="btn"
            href={`https://github.com/${REPO}/pkgs/container/unified-device-simulator`}
          >
            GHCR (Docker)
          </a>
        </div>
        <div className="badges">
          <a href={`${REPO_URL}/actions/workflows/ci.yml`}>
            <img alt="CI" src={`https://img.shields.io/github/actions/workflow/status/${REPO}/ci.yml?branch=master&label=CI`} />
          </a>
          <a href={`https://codecov.io/gh/${REPO}`}>
            <img alt="codecov" src={`https://codecov.io/gh/${REPO}/branch/master/graph/badge.svg`} />
          </a>
          <a href="https://www.nuget.org/packages/UnifiedDeviceSimulator/">
            <img alt="NuGet" src={`https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg`} />
          </a>
          <a href={`${REPO_URL}/releases/latest`}>
            <img alt="GitHub Release" src={`https://img.shields.io/github/v/release/${REPO}.svg`} />
          </a>
          <a href="https://dotnet.microsoft.com/download/dotnet/10.0">
            <img alt=".NET" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet" />
          </a>
          <a href="https://opensource.org/licenses/MIT">
            <img alt="License: MIT" src="https://img.shields.io/badge/License-MIT-yellow.svg" />
          </a>
        </div>
      </div>
    </section>
  );
}

function Shots() {
  return (
    <section id="shots">
      <div className="wrap">
        <h2>スクリーンショット</h2>
        <p className="sub">
          Web GUI は React + Vite 製の SPA。REST API と SignalR を 1 ポート（既定 5080）で配信します。
          クリックでフルサイズ（1920×1080）を別タブで開きます。
        </p>
        <div className="shots">
          {screenshots.map((s) => (
            <a
              className="shot"
              key={s.file}
              href={`./images/${s.file}.png`}
              target="_blank"
              rel="noopener"
              title="フルサイズで開く (1920×1080)"
            >
              <img className="frame" src={`./images/${s.file}.png`} alt={`${s.title} — ${s.caption}`} loading="lazy" />
              <span className="cap">
                <b>{s.title}</b> — {s.caption}
              </span>
            </a>
          ))}
        </div>
      </div>
    </section>
  );
}

function Features() {
  return (
    <section id="features">
      <div className="wrap">
        <h2>できること</h2>
        <div className="card table-wrap">
          <table>
            <thead>
              <tr>
                <th></th>
                <th>機能</th>
                <th>詳細</th>
              </tr>
            </thead>
            <tbody>
              {features.map((f) => (
                <tr key={f.name}>
                  <td className="ic">{f.icon}</td>
                  <td>
                    <b>{f.name}</b>
                  </td>
                  <td>{f.detail}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </section>
  );
}

function Dist() {
  const info = useDistInfo();
  const dash = '—';
  return (
    <section id="dist">
      <div className="wrap">
        <h2>配布状況</h2>
        <div className="dist">
          <div className="card">
            <h3>NuGet</h3>
            <div className="v">{info.nuget ?? dash}</div>
            <p>UnifiedDeviceSimulator — シミュレータ + クライアント同梱</p>
          </div>
          <div className="card">
            <h3>GitHub Release</h3>
            <div className="v">{info.release ?? dash}</div>
            <p>MSI / linux-x64 / osx-arm64（.NET 同梱・SDK 不要）</p>
          </div>
          <div className="card">
            <h3>GHCR</h3>
            <div className="v">:latest</div>
            <p>ghcr.io/n-arc-studio/unified-device-simulator</p>
          </div>
        </div>
        <p className="note">
          NuGet / Release のバージョンはこのページ表示時に各レジストリの公開 API
          から取得します。取得できない環境ではダッシュ表示になります。
        </p>
      </div>
    </section>
  );
}

function Quickstart() {
  const [active, setActive] = useState(0);
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(quickstarts[active].code);
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    } catch {
      /* clipboard 不可の環境では無視 */
    }
  };
  return (
    <section id="quickstart">
      <div className="wrap">
        <h2>はじめに</h2>
        <div className="tabs">
          {quickstarts.map((q, i) => (
            <button
              key={q.tab}
              type="button"
              className={`tab${i === active ? ' on' : ''}`}
              onClick={() => setActive(i)}
            >
              {q.tab}
            </button>
          ))}
        </div>
        <div className="panel">
          <button type="button" className="btn copy" onClick={copy}>
            {copied ? 'コピーしました' : 'コピー'}
          </button>
          <pre>{quickstarts[active].code}</pre>
        </div>
      </div>
    </section>
  );
}

function Protocols() {
  return (
    <section id="protocols">
      <div className="wrap">
        <h2>対応プロトコル</h2>
        <div className="proto">
          {protocols.map((p) => (
            <div className="card" key={p.name}>
              <span className="st">✅</span>
              <div className="name">{p.name}</div>
              <div className="meta">{p.models}</div>
              <div className="meta">
                既定ポート <span className="port">{p.port}</span>
              </div>
            </div>
          ))}
          <p className="proto-note">
            OPC UA はシミュレータではなく、起動中のシミュレータ全体を標準アドレス空間（OPC 30000 /
            PLCopen 準拠）として公開するノースバウンドレイヤです（既定ポート 4840）。
          </p>
        </div>
      </div>
    </section>
  );
}

function Architecture() {
  return (
    <section id="architecture">
      <div className="wrap">
        <h2>アーキテクチャ</h2>
        <a className="arch" href="./images/architecture.svg" target="_blank" rel="noopener" title="拡大して開く">
          <img src="./images/architecture.svg" alt="Unified Device Simulator のアーキテクチャ図" loading="lazy" />
        </a>
      </div>
    </section>
  );
}

function Docs() {
  return (
    <section id="docs" className="last">
      <div className="wrap">
        <h2>ドキュメント</h2>
        <div className="docs">
          {docLinks.map((d) => (
            <a className="card doc-link" key={d.href} href={d.href}>
              <b>{d.name}</b>
              <span>{d.desc}</span>
            </a>
          ))}
        </div>
      </div>
    </section>
  );
}

export default function App() {
  return (
    <>
      <Nav />
      <Hero />
      <Shots />
      <Features />
      <Dist />
      <Quickstart />
      <Protocols />
      <Architecture />
      <Docs />
      <div className="wrap">
        <footer>
          <span>
            © 2025 Unified Device Simulator. Licensed under{' '}
            <a href={`${REPO_URL}/blob/master/LICENSE`}>MIT</a>.
          </span>
          <span>n-arc-studio</span>
        </footer>
      </div>
    </>
  );
}
