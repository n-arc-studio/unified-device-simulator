import { useState } from 'react'
import Dashboard from './pages/Dashboard'
import Logs from './pages/Logs'
import Client from './pages/Client'
import MemoryMap from './pages/MemoryMap'
import HttpRunner from './pages/HttpRunner'
import ConfigFile from './pages/ConfigFile'
import Settings from './pages/Settings'
import Manual from './pages/Manual'
import Login from './pages/Login'
import Users from './pages/Users'
import { ToastProvider } from './components/Toast'
import { PasswordModal } from './components/PasswordModal'
import { AppStateProvider } from './store'
import { AuthProvider } from './components/AuthProvider'
import { useAuth } from './auth-context'
import { useAppState } from './app-context'
import { StatusDot } from './components/ui'
import { LocaleProvider } from './i18n/LocaleProvider'
import { useI18n } from './i18n/locale-context'
import type { TKey } from './i18n/dict'

type Tab = 'dashboard' | 'logs' | 'client' | 'map' | 'http' | 'config' | 'manual' | 'users' | 'settings'

type NavItem = { id: Tab; labelKey: TKey; icon: string; adminOnly?: boolean }

/**
 * サイドバーの並びは「運用 → ツール → 設定 → ヘルプ」(#102)。
 * 見るだけの運用系を最上位、試すツール、設定系は並べて比較できる位置にまとめ、
 * リファレンス（マニュアル）は最終手段なので末尾に置く。
 */
const navSections: Array<{ titleKey: TKey; items: NavItem[] }> = [
  {
    titleKey: 'nav.section.ops',
    items: [
      { id: 'dashboard', labelKey: 'nav.dashboard', icon: '◧' },
      { id: 'logs', labelKey: 'nav.logs', icon: '☰' },
    ],
  },
  {
    titleKey: 'nav.section.tools',
    items: [
      { id: 'client', labelKey: 'nav.client', icon: '⇄' },
      { id: 'map', labelKey: 'nav.map', icon: '▦' },
      { id: 'http', labelKey: 'nav.http', icon: '⌁' },
    ],
  },
  {
    titleKey: 'nav.section.config',
    items: [
      { id: 'config', labelKey: 'nav.config', icon: '❯' },
      { id: 'settings', labelKey: 'nav.settings', icon: '⚙' },
      { id: 'users', labelKey: 'nav.users', icon: '👤', adminOnly: true },
    ],
  },
  {
    titleKey: 'nav.section.help',
    items: [{ id: 'manual', labelKey: 'nav.manual', icon: '?' }],
  },
]

function Shell() {
  const [tab, setTab] = useState<Tab>('dashboard')
  const [navOpen, setNavOpen] = useState(false)
  const [passwordOpen, setPasswordOpen] = useState(false)
  const { runningCount, sims, connectionCount, ready, error, liveConnected, version, refresh } = useAppState()
  const { t } = useI18n()
  const { user, isAdmin, logout } = useAuth()

  const select = (id: Tab) => {
    setTab(id)
    setNavOpen(false)
  }

  // 管理者向け項目を落とした結果、中身の空になったセクションは見出しごと消す。
  const sections = navSections
    .map((s) => ({ ...s, items: s.items.filter((n) => !n.adminOnly || isAdmin) }))
    .filter((s) => s.items.length > 0)

  return (
    <div className="grid-bg flex h-full flex-col">
      <a href="#main" className="skip-link">
        {t('a11y.skip')}
      </a>

      <header className="flex h-14 shrink-0 items-center justify-between border-b border-line bg-ink-900/80 px-4 backdrop-blur lg:px-5">
        <div className="flex items-center gap-3">
          <button
            className="btn btn-ghost lg:hidden"
            onClick={() => setNavOpen(true)}
            aria-label={t('a11y.openMenu')}
            aria-expanded={navOpen}
          >
            ☰
          </button>
          <div className="flex h-8 w-8 items-center justify-center rounded-md bg-accent-600 font-mono text-sm font-bold text-ink-950">
            UDS
          </div>
          <div>
            <div className="text-sm font-bold tracking-wide text-slate-100">{t('app.title')}</div>
            <div className="hidden text-[10px] text-slate-500 sm:block">{t('app.subtitle')}</div>
          </div>
        </div>
        <div className="flex items-center gap-3 text-xs lg:gap-4">
          <span
            className={`badge ${runningCount > 0 ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-500'}`}
            title={runningCount > 0 ? t('app.runningCount', { n: runningCount }) : t('app.stopped')}
          >
            {runningCount > 0 ? t('app.statusOnline') : t('app.statusIdle')}
          </span>
          {/* サーバーのバージョン。/api/health から取得し、取れない間は unknown (#108)。 */}
          <span className="hidden font-mono text-slate-500 md:inline">{version ? `v${version}` : t('app.versionUnknown')}</span>

          {/* ログイン中のユーザー表示 (#72)。 */}
          {user && (
            <span className="hidden items-center gap-2 rounded-md border border-line bg-ink-800 px-2 py-1 sm:flex">
              <span className="font-mono text-slate-200">{user.userName}</span>
              {user.roles.map((r) => (
                <span key={r} className="badge bg-accent-600/15 text-accent-400">
                  {r}
                </span>
              ))}
            </span>
          )}
          <button
            className="btn btn-ghost"
            onClick={() => setPasswordOpen(true)}
            title={t('auth.changePassword')}
            aria-label={t('auth.changePassword')}
          >
            🔑
          </button>
          <button
            className="btn btn-ghost"
            onClick={() => void logout()}
            title={t('auth.logout')}
            aria-label={t('auth.logout')}
          >
            ⎋
          </button>

          <button
            className="btn btn-ghost h-7 w-7 justify-center p-0"
            onClick={() => select('manual')}
            aria-label={t('manual.open')}
            title={t('manual.open')}
          >
            ?
          </button>
        </div>
      </header>

      <div className="flex min-h-0 flex-1">
        {navOpen && (
          <div
            className="fixed inset-0 z-20 bg-black/50 lg:hidden"
            onClick={() => setNavOpen(false)}
            aria-hidden="true"
          />
        )}

        <nav
          aria-label={t('nav.aria')}
          className={`fixed inset-y-0 left-0 z-30 flex w-52 shrink-0 transform flex-col gap-1 border-r border-line bg-ink-900/95 p-3 backdrop-blur transition-transform duration-200 lg:static lg:translate-x-0 lg:bg-ink-900/60 ${
            navOpen ? 'translate-x-0' : '-translate-x-full'
          }`}
        >
          {sections.map((s, i) => (
            <div key={s.titleKey} className={i > 0 ? 'mt-2 border-t border-line pt-3' : undefined}>
              <div className="px-3 pb-1 text-[10px] font-semibold uppercase tracking-widest text-slate-500">
                {t(s.titleKey)}
              </div>
              <div className="flex flex-col gap-1">
                {s.items.map((n) => (
                  <button
                    key={n.id}
                    onClick={() => select(n.id)}
                    aria-current={tab === n.id ? 'page' : undefined}
                    className={`flex items-center gap-3 rounded-md px-3 py-2 text-left text-sm font-medium transition ${
                      tab === n.id
                        ? 'bg-accent-600/15 text-accent-400 shadow-[inset_2px_0_0_#22d3ee]'
                        : 'text-slate-400 hover:bg-ink-800 hover:text-slate-200'
                    }`}
                  >
                    <span className="w-4 text-center" aria-hidden="true">
                      {n.icon}
                    </span>
                    {t(n.labelKey)}
                  </button>
                ))}
              </div>
            </div>
          ))}

          <div className="mt-auto rounded-md border border-line bg-ink-850 p-3 text-[11px] leading-relaxed text-slate-500">
            <div className="mb-1 font-semibold text-slate-400">{t('app.backendTitle')}</div>
            {t('app.backendBody')}
            <div
              className={`mt-2 flex items-center gap-1.5 ${liveConnected ? 'text-ok' : 'text-warn'}`}
              role="status"
              aria-live="polite"
            >
              <StatusDot on={liveConnected} />
              {t(liveConnected ? 'app.liveOn' : 'app.liveOff')}
            </div>
          </div>
        </nav>

        <main id="main" className="scroll-thin min-w-0 flex-1 overflow-auto p-4 lg:p-5">
          {error && (
            <div
              role="alert"
              className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-md border border-err/40 bg-err/10 px-4 py-3 text-sm text-err"
            >
              <span className="break-all">{t('app.offline', { msg: error })}</span>
              <button className="btn btn-ghost" onClick={() => void refresh()}>
                {t('app.retry')}
              </button>
            </div>
          )}
          {tab === 'dashboard' && <Dashboard />}
          {tab === 'logs' && <Logs />}
          {tab === 'client' && <Client />}
          {tab === 'map' && <MemoryMap />}
          {tab === 'http' && <HttpRunner />}
          {tab === 'config' && <ConfigFile />}
          {tab === 'manual' && <Manual />}
          {tab === 'users' && isAdmin && <Users />}
          {tab === 'settings' && <Settings />}
        </main>
      </div>

      <footer className="flex h-7 shrink-0 flex-wrap items-center justify-between gap-2 border-t border-line bg-ink-900 px-4 font-mono text-[11px] text-slate-500 lg:px-5">
        <span>{ready ? t('app.footerReady') : t('app.footerConnecting')}</span>
        <span>{t('app.footerStats', { run: runningCount, total: sims.length, clients: connectionCount })}</span>
      </footer>

      {passwordOpen && <PasswordModal onClose={() => setPasswordOpen(false)} />}
    </div>
  )
}

/** 認証ゲート (#72)。認証完了まで本体 UI（と SignalR 接続）をマウントしない。 */
function Gate() {
  const { status } = useAuth()
  const { t } = useI18n()

  if (status === 'checking') {
    return (
      <div className="grid-bg flex h-full items-center justify-center text-sm text-slate-400">{t('common.loading')}</div>
    )
  }
  if (status === 'anonymous') return <Login />

  // 認証中だけ API / WebSocket を接続する (#72)。
  return (
    <AppStateProvider>
      <Shell />
    </AppStateProvider>
  )
}

export default function App() {
  return (
    <LocaleProvider>
      {/* AppStateProvider は競合などをトーストで出すため、Toast を外側に置く (#71)。 */}
      <ToastProvider>
        <AuthProvider>
          <Gate />
        </AuthProvider>
      </ToastProvider>
    </LocaleProvider>
  )
}
