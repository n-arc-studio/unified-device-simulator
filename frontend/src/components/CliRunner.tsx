import { useEffect, useMemo, useState } from 'react'
import { Card } from './ui'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import type { SimulatorRow } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api, ApiError } from '../api/client'
import type { ExecutionEntry } from '../app-context'

/** コンソールクライアントが受け付けるオプション。 */
type CliOption = 'protocol' | 'series' | 'address' | 'value' | 'format' | 'host' | 'port' | 'udp' | 'json'

const allOptions: CliOption[] = ['protocol', 'series', 'address', 'value', 'format', 'host', 'port', 'udp', 'json']

/**
 * コマンドごとに「使えない」オプション。
 * 未知のコマンドはここに出ないため全オプション編集可能になり、バックエンドへ増やせば GUI にも出る (#62)。
 */
const notSupported: Record<string, CliOption[]> = {
  read: ['value'],
  write: ['format'],
  'list-devices': ['address', 'value', 'format'],
  status: ['series', 'address', 'value', 'format'],
}

const formats = ['short', 'dec', 'hex', 'bin', 'float']

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/**
 * コンソールクライアントコマンドを GUI から実行するランナー (#62)。
 * クライアント画面に置き、接続中のシミュレータのホスト・ポート・プロトコルを自動入力する。
 * 実行結果はローカルに持たず、共有の実行履歴へ積む。
 */
export function CliRunner({ sim }: { sim?: SimulatorRow | null }) {
  const toast = useToast()
  const { t, intl } = useI18n()
  const { protocols, refresh, executions, pushExecution, clearExecutions } = useAppState()

  const [commands, setCommands] = useState<string[]>([])
  const [cmd, setCmd] = useState('')
  const [endpoint, setEndpoint] = useState({ protocol: 'mitsubishi', host: '127.0.0.1', port: '5000' })
  const [series, setSeries] = useState('QJ71E71_Binary_Station1')
  const [address, setAddress] = useState('D100')
  const [value, setValue] = useState('1234')
  const [format, setFormat] = useState('short')
  const [udp, setUdp] = useState(false)
  const [json, setJson] = useState(true)
  const [running, setRunning] = useState(false)

  const { protocol, host, port } = endpoint

  // バックエンドが許可しているコマンド一覧。増えればピッカーにも自動で出る。
  useEffect(() => {
    let cancelled = false
    api.cliCommands().then(
      (list) => {
        if (cancelled) return
        setCommands(list)
        setCmd((prev) => (list.includes(prev) ? prev : (list[0] ?? '')))
      },
      () => {
        if (!cancelled) setCommands([])
      },
    )
    return () => {
      cancelled = true
    }
  }, [])

  // 接続中のシミュレータが変わったら host / port / protocol を自動入力する（手動で上書きできる）。
  useEffect(() => {
    if (!sim?.serverId) return
    // oxlint-disable-next-line react/set-state-in-effect
    setEndpoint((prev) => ({
      ...prev,
      protocol: sim.protocol,
      port: sim.tcp != null ? String(sim.tcp) : prev.port,
    }))
  }, [sim?.protocol, sim?.serverId, sim?.tcp])

  const seriesOptions = useMemo(
    () => protocols.find((p) => p.id === protocol)?.series ?? [],
    [protocol, protocols],
  )

  const visible = useMemo(() => allOptions.filter((o) => !(notSupported[cmd] ?? []).includes(o)), [cmd])
  const show = (o: CliOption) => visible.includes(o) && !(o === 'series' && seriesOptions.length === 0)

  const args = useMemo(() => {
    const a: string[] = []
    if (show('protocol')) a.push('--protocol', protocol)
    if (show('series')) a.push('--series', series)
    if (show('address')) a.push('--address', address)
    if (show('value')) a.push('--value', value)
    if (show('format')) a.push('--format', format)
    if (show('host')) a.push('--host', host)
    if (show('port')) a.push('--port', port)
    if (show('udp') && udp) a.push('--udp')
    if (show('json') && json) a.push('--json')
    return a
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [address, cmd, format, host, json, port, protocol, series, udp, value, visible, seriesOptions])

  const commandLine = useMemo(
    () => (cmd === '' ? '' : ['UnifiedDeviceSimulator.Console', cmd, ...args].join(' ')),
    [args, cmd],
  )

  const cliHistory = useMemo(() => executions.filter((e) => e.kind === 'cli'), [executions])

  const run = async () => {
    if (!cmd) return
    setRunning(true)
    try {
      const res = await api.runCli({ command: cmd, args })
      pushExecution({
        kind: 'cli',
        label: commandLine,
        exitCode: res.exitCode,
        statusText: `exit ${res.exitCode}`,
        ok: res.exitCode === 0,
        elapsedMs: res.elapsedMs,
        output: res.stdout,
        errorText: res.stderr,
      })
      toast.push(t('cli.toast.done', { code: res.exitCode, ms: res.elapsedMs }), res.exitCode === 0 ? 'success' : 'warn')
      if (cmd === 'write' || cmd === 'status') void refresh()
    } catch (e) {
      const msg = message(e)
      pushExecution({
        kind: 'cli',
        label: commandLine,
        exitCode: null,
        statusText: 'error',
        ok: false,
        elapsedMs: 0,
        output: '',
        errorText: msg,
      })
      if (e instanceof ApiError && e.status === 404) {
        toast.push(t('cli.bridgeOff'), 'error')
      } else {
        toast.push(t('dash.toast.startFailed', { msg }), 'error')
      }
    } finally {
      setRunning(false)
    }
  }

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(commandLine)
      toast.push(t('cli.toast.copied'), 'info')
    } catch {
      toast.push(t('cli.toast.copied'), 'info')
    }
  }

  return (
    <Card title={t('client.cli.title')}>
      <p className="mb-3 text-xs text-slate-500">{t('client.cli.desc')}</p>

      <div className="mb-3 flex flex-wrap gap-1">
        {commands.map((c) => (
          <button key={c} onClick={() => setCmd(c)} className={`btn ${cmd === c ? 'btn-primary' : 'btn-ghost'}`}>
            {c}
          </button>
        ))}
        {commands.length === 0 && <span className="self-center text-[11px] text-slate-500">{t('common.loading')}</span>}
      </div>

      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        {show('protocol') && (
          <label className="text-xs text-slate-400">
            {t('common.protocol')}
            <select
              className="field mt-1 w-full"
              value={protocol}
              onChange={(e) => setEndpoint((prev) => ({ ...prev, protocol: e.target.value }))}
            >
              {(protocols.filter((p) => p.simulatorAvailable).length > 0
                ? protocols.filter((p) => p.simulatorAvailable)
                : protocols
              ).map((p) => (
                <option key={p.id} value={p.id}>
                  {p.id}
                </option>
              ))}
            </select>
          </label>
        )}

        {show('series') && (
          <label className="text-xs text-slate-400">
            {t('common.series')}
            <select className="field mt-1 w-full" value={series} onChange={(e) => setSeries(e.target.value)}>
              {seriesOptions.map((s) => (
                <option key={s} value={s}>
                  {s}
                </option>
              ))}
            </select>
          </label>
        )}

        {show('address') && (
          <label className="text-xs text-slate-400">
            {t('common.address')}
            <input className="field mt-1 w-full font-mono" value={address} onChange={(e) => setAddress(e.target.value)} />
          </label>
        )}

        {show('value') && (
          <label className="text-xs text-slate-400">
            {t('client.writeVal')}
            <input className="field mt-1 w-full font-mono" value={value} onChange={(e) => setValue(e.target.value)} />
          </label>
        )}

        {show('format') && (
          <label className="text-xs text-slate-400">
            {t('cli.format')}
            <select className="field mt-1 w-full" value={format} onChange={(e) => setFormat(e.target.value)}>
              {formats.map((f) => (
                <option key={f}>{f}</option>
              ))}
            </select>
          </label>
        )}

        {show('host') && (
          <label className="text-xs text-slate-400">
            {t('common.host')}
            <input
              className="field mt-1 w-full font-mono"
              value={host}
              onChange={(e) => setEndpoint((prev) => ({ ...prev, host: e.target.value }))}
            />
          </label>
        )}
        {show('port') && (
          <label className="text-xs text-slate-400">
            {t('common.port')}
            <input
              className="field mt-1 w-full font-mono"
              value={port}
              onChange={(e) => setEndpoint((prev) => ({ ...prev, port: e.target.value }))}
            />
          </label>
        )}

        {(show('udp') || show('json')) && (
          <div className="flex items-end gap-4 pb-1">
            {show('udp') && (
              <label className="flex items-center gap-1.5 text-xs text-slate-400">
                <input type="checkbox" checked={udp} onChange={(e) => setUdp(e.target.checked)} className="accent-cyan-500" />
                {t('client.cli.opt.udp')}
              </label>
            )}
            {show('json') && (
              <label className="flex items-center gap-1.5 text-xs text-slate-400">
                <input type="checkbox" checked={json} onChange={(e) => setJson(e.target.checked)} className="accent-cyan-500" />
                {t('client.cli.opt.json')}
              </label>
            )}
          </div>
        )}
      </div>

      <div className="mt-4 rounded-md border border-line bg-ink-900 p-3">
        <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.command')}</div>
        <code className="block break-all font-mono text-xs text-accent-400">{commandLine}</code>
      </div>

      <div className="mt-3 flex flex-wrap items-center gap-2">
        <button className="btn btn-primary" onClick={() => void run()} disabled={running || cmd === ''}>
          {running && <span className="spinner" aria-hidden="true" />}
          {t('common.run')}
        </button>
        <button className="btn btn-ghost" onClick={() => void copy()} disabled={commandLine === ''}>
          {t('common.copy')}
        </button>
        {sim?.serverId && <span className="text-[11px] text-slate-500">{t('client.cli.prefilled')}</span>}
      </div>

      <div className="mt-4 flex items-center justify-between">
        <div className="text-[11px] uppercase tracking-widest text-slate-500">{t('client.cli.history')}</div>
        <button className="btn btn-ghost" onClick={clearExecutions} disabled={cliHistory.length === 0}>
          {t('client.cli.clear')}
        </button>
      </div>
      {cliHistory.length === 0 ? (
        <p className="mt-2 rounded-md bg-ink-950 px-3 py-6 text-center font-mono text-[11px] text-slate-500">
          {t('client.cli.historyEmpty')}
        </p>
      ) : (
        <ul className="scroll-thin mt-2 max-h-80 space-y-2 overflow-auto">
          {cliHistory.map((e) => (
            <CliHistoryRow key={e.id} entry={e} intl={intl} />
          ))}
        </ul>
      )}
    </Card>
  )
}

/** 実行履歴 1 件。ヘッダー行をクリックすると出力を開閉する。 */
function CliHistoryRow({ entry, intl }: { entry: ExecutionEntry; intl: string }) {
  const { t } = useI18n()
  const [open, setOpen] = useState(false)
  const time = new Date(entry.startedAt).toLocaleTimeString(intl, { hour12: false })

  return (
    <li className="rounded-md border border-line bg-ink-950">
      <button
        className="flex w-full items-center gap-2 px-3 py-2 text-left"
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
      >
        <span className={`badge shrink-0 ${entry.ok ? 'bg-ok/15 text-ok' : 'bg-err/15 text-err'}`}>{entry.statusText}</span>
        <span className="shrink-0 font-mono text-[11px] text-slate-500">{time}</span>
        <span className="shrink-0 font-mono text-[11px] text-slate-500">{entry.elapsedMs} ms</span>
        <code className="min-w-0 flex-1 truncate font-mono text-[11px] text-slate-300">{entry.label}</code>
        <span aria-hidden="true" className="text-slate-500">
          {open ? '▾' : '▸'}
        </span>
      </button>
      {open && (
        <div className="grid gap-2 border-t border-line p-3 lg:grid-cols-2">
          <div>
            <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.stdout')}</div>
            <pre className="scroll-thin max-h-56 overflow-auto font-mono text-[11px] leading-relaxed text-slate-300">
              {entry.output.trim() === '' ? t('cli.noOutput') : entry.output}
            </pre>
          </div>
          <div>
            <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.stderr')}</div>
            <pre className="scroll-thin max-h-56 overflow-auto font-mono text-[11px] leading-relaxed text-err/90">
              {entry.errorText.trim() === '' ? t('cli.noOutput') : entry.errorText}
            </pre>
          </div>
        </div>
      )}
    </li>
  )
}
