import { useCallback, useEffect, useMemo, useState } from 'react'
import { Card } from '../components/ui'
import { CliRunner } from '../components/CliRunner'
import { ExecutionHistory } from '../components/ExecutionHistory'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import { api } from '../api/client'
import { encodeWriteValue, formatBytes, readFormats, type ReadFormat } from '../format'
import type { DeviceInfoDto, DeviceWriteBody } from '../api/types'

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/**
 * クライアント画面。起動中のシミュレータを対象にデバイスの読み書きと、
 * 対応デバイス種別の参照を行う。継続監視はダッシュボードのデバイスモニタに一本化している。
 */
export default function Client() {
  const { sims, protocols, addWatch, pushExecution } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const running = useMemo(() => sims.filter((s) => s.running), [sims])

  const [target, setTarget] = useState('')
  const [attached, setAttached] = useState('')
  const [format, setFormat] = useState<ReadFormat>('ushort')
  const [kind, setKind] = useState('D')
  const [number, setNumber] = useState('100')
  const [words, setWords] = useState('1')
  const [writeVal, setWriteVal] = useState('1234')
  const [readResult, setReadResult] = useState<string | null>(null)

  const [devProtocol, setDevProtocol] = useState('mitsubishi')
  const [devSeries, setDevSeries] = useState('')
  const [devices, setDevices] = useState<DeviceInfoDto[]>([])
  const [devQuery, setDevQuery] = useState('')
  const [devKindFilter, setDevKindFilter] = useState<'all' | 'bit' | 'word'>('all')

  // 接続先が停止・削除されたら自動的に切断扱いになる
  const serverId = running.some((s) => (s.serverId ?? '') === attached) ? attached : ''
  const connected = serverId !== ''

  const addr = useMemo(() => `${kind.toUpperCase()}${number}`, [kind, number])

  /** 「ワード数」欄は読み書き・監視追加で共通に使うので 1 箇所だけで解決する (#134)。 */
  const size = useMemo(() => Number(words) || 1, [words])

  /**
   * 書込値を書式 × ワード数でエンコードし、送出可否を先に決める (#134)。
   * 非数値や範囲外は 0 として書かず、欄直下のエラーで返す。
   */
  const encoded = useMemo(() => encodeWriteValue(writeVal, format, size), [writeVal, format, size])
  const writeError = encoded.ok ? null : t(encoded.key, encoded.params)

  /** CLI ランナーへ自動入力する対象。接続中が最優先、無ければ「接続」カードの選択を使う。 */
  const cliSim = useMemo(
    () => running.find((s) => (s.serverId ?? '') === (serverId !== '' ? serverId : target)) ?? null,
    [running, serverId, target],
  )

  // --- デバイス種別カタログ ---------------------------------------------
  useEffect(() => {
    let cancelled = false
    api
      .devices(devProtocol)
      .then((rows) => {
        if (!cancelled) setDevices(rows)
      })
      .catch(() => {
        if (!cancelled) setDevices([])
      })
    return () => {
      cancelled = true
    }
  }, [devProtocol])

  useEffect(() => {
    let cancelled = false
    api
      .series(devProtocol)
      .then((rows) => {
        if (cancelled) return
        const names = rows.map((r) => r.name)
        setDevSeries((prev) => (names.includes(prev) ? prev : (names[0] ?? '')))
      })
      .catch(() => {
        /* カタログ無しプロトコルは無視 */
      })
    return () => {
      cancelled = true
    }
  }, [devProtocol])

  /** 検索語と bit / word トグルを両方満たす種別。一覧の描画と件数表示で共有する。 */
  const visibleDevices = useMemo(() => {
    const q = devQuery.trim().toLowerCase()
    return devices.filter((d) => {
      if (devKindFilter === 'bit' && d.isWord) return false
      if (devKindFilter === 'word' && !d.isWord) return false
      if (q === '') return true
      const code = d.code.toString(16).toUpperCase().padStart(2, '0').toLowerCase()
      return (
        d.type.toLowerCase().includes(q) ||
        d.name.toLowerCase().includes(q) ||
        code.includes(q) ||
        `0x${code}`.includes(q)
      )
    })
  }, [devices, devQuery, devKindFilter])

  const filtering = devQuery.trim() !== '' || devKindFilter !== 'all'

  const doRead = useCallback(async () => {
    if (!serverId) return
    const startedAt = performance.now()
    try {
      const snap = await api.readDevice(serverId, kind.toUpperCase(), Number(number) || 0, size)
      if (snap.bytes.length === 0) {
        setReadResult(null)
        toast.push(t('client.toast.readEmpty', { addr }), 'warn')
        pushExecution({
          kind: 'read',
          label: addr,
          exitCode: 1,
          statusText: t('client.toast.readEmpty', { addr }),
          ok: false,
          elapsedMs: Math.round(performance.now() - startedAt),
          output: '',
          errorText: t('client.toast.readEmpty', { addr }),
          detail: `${serverId} · size=${size}`,
        })
        return
      }
      const value = formatBytes(snap.bytes, format, size)
      setReadResult(value)
      toast.push(t('client.toast.read', { addr }), 'info')
      pushExecution({
        kind: 'read',
        label: addr,
        exitCode: 0,
        statusText: value,
        ok: true,
        elapsedMs: Math.round(performance.now() - startedAt),
        output: value,
        errorText: '',
        detail: `${serverId} · size=${size} · format=${format}`,
      })
    } catch (e) {
      const msg = message(e)
      toast.push(t('client.toast.readFailed', { msg }), 'error')
      pushExecution({
        kind: 'read',
        label: addr,
        exitCode: 1,
        statusText: msg,
        ok: false,
        elapsedMs: Math.round(performance.now() - startedAt),
        output: '',
        errorText: msg,
        detail: `${serverId} · size=${size} · format=${format}`,
      })
    }
  }, [addr, format, kind, number, pushExecution, serverId, size, t, toast])

  const doWrite = useCallback(async () => {
    if (!serverId) return
    // 不正な値は送出そのものを止める（暗黙に 0 を書かない）(#134)。
    if (!encoded.ok) return
    const startedAt = performance.now()
    try {
      // 書式 × ワード数 × 語順で組み立てたバイト列を送る。1 ワード整数変換は float を潰す (#134)。
      const body: DeviceWriteBody = { bytes: encoded.bytes }
      const snap = await api.writeDevice(serverId, kind.toUpperCase(), Number(number) || 0, body, size)
      const value = formatBytes(snap.bytes, format, size)
      setReadResult(value)
      toast.push(t('client.toast.written', { addr, value: writeVal }), 'success')
      pushExecution({
        kind: 'write',
        label: `${addr} ← ${writeVal}`,
        exitCode: 0,
        statusText: 'OK',
        ok: true,
        elapsedMs: Math.round(performance.now() - startedAt),
        output: value,
        errorText: '',
        detail: `${serverId} · size=${size} · body=${JSON.stringify(body)}`,
      })
    } catch (e) {
      const msg = message(e)
      toast.push(t('client.toast.writeFailed', { msg }), 'error')
      pushExecution({
        kind: 'write',
        label: `${addr} ← ${writeVal}`,
        exitCode: 1,
        statusText: msg,
        ok: false,
        elapsedMs: Math.round(performance.now() - startedAt),
        output: '',
        errorText: msg,
        detail: `${serverId} · size=${size}`,
      })
    }
  }, [addr, encoded, format, kind, number, pushExecution, serverId, size, t, toast, writeVal])

  /** 監視対象はダッシュボードのデバイスモニタと共通の一覧を使う。選択中のシミュレーター・書式・語数をそのまま引き渡す (#74, #98)。 */
  const addToMonitor = () => {
    if (!addWatch(addr, serverId, format, size)) {
      toast.push(t('client.toast.monExists', { addr }), 'warn')
      return
    }
    toast.push(t('client.toast.monAdded', { addr }), 'success')
  }

  return (
    <div className="space-y-4">
      <Card title={t('client.connTitle')}>
        <p className="mb-3 text-xs text-slate-500">{t('client.connDesc')}</p>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <label className="text-xs text-slate-400">
            {t('client.simulator')}
            <select
              className="field mt-1 w-full"
              value={target}
              onChange={(e) => {
                const next = e.target.value
                setTarget(next)
                // 接続先を選ぶと、対応デバイス一覧のプロトコルも同じ値に寄せる（手動変更は許容）。
                const picked = running.find((s) => (s.serverId ?? '') === next)
                if (picked) setDevProtocol(picked.protocol)
              }}
            >
              <option value="">-</option>
              {running.map((s) => (
                <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                  {s.serverId} ({s.protocol})
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('common.protocol')}
            <input
              className="field mt-1 w-full"
              value={
                protocols.find((p) => p.id === running.find((s) => s.serverId === target)?.protocol)?.displayName ?? '-'
              }
              readOnly
            />
          </label>
          <label className="text-xs text-slate-400">
            {t('common.host')}
            <input className="field mt-1 w-full font-mono" defaultValue="127.0.0.1" readOnly />
          </label>
          <label className="text-xs text-slate-400">
            {t('common.port')}
            <input
              className="field mt-1 w-full font-mono"
              value={running.find((s) => s.serverId === target)?.tcp ?? '-'}
              readOnly
            />
          </label>
        </div>
        {running.length === 0 && <p className="mt-3 text-[11px] text-warn">{t('client.noSim')}</p>}
        <div className="mt-4 flex items-center gap-3">
          {connected ? (
            <button
              className="btn btn-danger"
              onClick={() => {
                setAttached('')
                toast.push(t('client.toast.disconnected'), 'warn')
              }}
            >
              {t('client.disconnect')}
            </button>
          ) : (
            <button
              className="btn btn-primary"
              disabled={!target}
              onClick={() => {
                setAttached(target)
                const s = running.find((x) => x.serverId === target)
                toast.push(t('client.toast.connected', { protocol: s?.protocol ?? target, transport: 'TCP' }), 'success')
              }}
            >
              {t('client.connect')}
            </button>
          )}
          <span
            className={`badge ${connected ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-500'}`}
            aria-live="polite"
          >
            {connected ? t('client.stateConnected') : t('client.stateDisconnected')}
          </span>
        </div>
      </Card>

      <Card title={t('client.rwTitle')}>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-5">
          <label className="text-xs text-slate-400">
            {t('client.kind')}
            <input className="field mt-1 w-full font-mono" value={kind} onChange={(e) => setKind(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.number')}
            <input className="field mt-1 w-full font-mono" value={number} onChange={(e) => setNumber(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.words')}
            <input className="field mt-1 w-full font-mono" value={words} onChange={(e) => setWords(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.format')}
            <select className="field mt-1 w-full" value={format} onChange={(e) => setFormat(e.target.value as ReadFormat)}>
              {readFormats.map((f) => (
                <option key={f}>{f}</option>
              ))}
            </select>
          </label>
          <div className="text-xs text-slate-400">
            <label htmlFor="client-writeval">{t('client.writeVal')}</label>
            <input
              id="client-writeval"
              className="field mt-1 w-full font-mono"
              aria-invalid={writeError !== null}
              aria-describedby={writeError ? 'client-writeval-err' : undefined}
              value={writeVal}
              onChange={(e) => setWriteVal(e.target.value)}
            />
            {writeError && (
              <p id="client-writeval-err" className="mt-1 text-[11px] text-err">
                {writeError}
              </p>
            )}
          </div>
        </div>
        <div className="mt-3 flex flex-wrap gap-2">
          <button className="btn btn-ghost" disabled={!connected} onClick={() => void doRead()}>
            {t('client.btnRead')}
          </button>
          <button className="btn btn-primary" disabled={!connected || writeError !== null} onClick={() => void doWrite()}>
            {t('client.btnWrite')}
          </button>
          <button className="btn btn-ghost" onClick={addToMonitor}>
            {t('client.btnAddMon')}
          </button>
          {!connected && <span className="self-center text-[11px] text-slate-500">{t('client.needConnect')}</span>}
        </div>
        <div className="mt-4 rounded-md border border-line bg-ink-900 p-3">
          <div className="text-[11px] uppercase tracking-widest text-slate-500">{t('client.readResult')}</div>
          <div className="mt-1 font-mono text-lg text-accent-400" aria-live="polite">
            {readResult ?? '—'} <span className="text-xs text-slate-500">({format}, {addr})</span>
          </div>
          <p className="mt-2 text-[11px] text-slate-500">{t('client.monHint')}</p>
        </div>
      </Card>

      <ExecutionHistory defaultFilter="all" />

      <CliRunner sim={cliSim} />

      <Card
        title={t('client.devicesTitle', { n: devices.length })}
        actions={
          filtering ? (
            <span className="font-mono text-[11px] text-slate-400">
              {t('client.devCountFiltered', { m: visibleDevices.length, n: devices.length })}
            </span>
          ) : undefined
        }
      >
        <div className="mb-3 flex flex-wrap items-center gap-2">
          <select
            className="field w-40"
            value={devProtocol}
            onChange={(e) => setDevProtocol(e.target.value)}
            aria-label={t('common.protocol')}
          >
            {protocols.map((p) => (
              <option key={p.id} value={p.id}>
                {p.displayName}
              </option>
            ))}
          </select>
          <input
            className="field min-w-[12rem] flex-1"
            value={devQuery}
            onChange={(e) => setDevQuery(e.target.value)}
            placeholder={t('client.devSearch')}
            aria-label={t('client.devSearch')}
          />
          <div className="flex gap-1" role="group" aria-label={t('client.devCol.kind')}>
            {(['all', 'bit', 'word'] as const).map((k) => (
              <button
                key={k}
                type="button"
                aria-pressed={devKindFilter === k}
                className={`btn ${devKindFilter === k ? 'btn-primary' : 'btn-ghost'}`}
                onClick={() => setDevKindFilter(k)}
              >
                {k === 'all' ? t('client.devKindAll') : k === 'bit' ? t('client.devKindBit') : t('client.devKindWord')}
              </button>
            ))}
          </div>
          {devSeries && (
            <input className="field w-56 font-mono" value={devSeries} readOnly aria-label={t('common.series')} />
          )}
        </div>
        <div className="scroll-thin h-[60vh] min-h-[400px] overflow-auto">
          <table className="tbl">
            <thead className="sticky top-0 bg-ink-850">
              <tr>
                <th className="w-20">{t('client.devCol.type')}</th>
                <th className="w-20">{t('client.devCol.code')}</th>
                <th className="w-20">{t('client.devCol.kind')}</th>
                <th>{t('common.description')}</th>
              </tr>
            </thead>
            <tbody>
              {visibleDevices.map((d) => (
                <tr key={`${d.type}-${d.code}`}>
                  <td className="font-mono font-semibold text-accent-400">{d.type}</td>
                  <td className="font-mono text-xs">
                    0x{d.code.toString(16).toUpperCase().padStart(2, '0')}
                  </td>
                  <td>
                    <span className={`badge ${d.isWord ? 'bg-info/15 text-info' : 'bg-warn/15 text-warn'}`}>
                      {d.isWord ? 'word' : 'bit'}
                    </span>
                  </td>
                  <td className="text-xs text-slate-500">{d.name}</td>
                </tr>
              ))}
              {devices.length === 0 && (
                <tr>
                  <td colSpan={4} className="py-10 text-center text-slate-500">
                    {t('common.empty')}
                  </td>
                </tr>
              )}
              {devices.length > 0 && visibleDevices.length === 0 && (
                <tr>
                  <td colSpan={4} className="py-10 text-center text-slate-500">
                    {t('client.devNoMatch')}
                  </td>
                </tr>
              )}
              {visibleDevices.length > 0 && (
                <tr>
                  <td colSpan={4} className="py-3 text-center font-mono text-[11px] text-slate-500">
                    {t('client.devEnd', { n: visibleDevices.length })}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  )
}
