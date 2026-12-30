import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card, Sparkline } from './ui'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import type { WatchEntry } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import { parseAddress } from '../api/address'
import type { DeviceInfoDto } from '../api/types'
import {
  byteOrderLabelKeys,
  byteOrders,
  interpretBytes,
  readFormats,
  requiredBytes,
  type ByteOrderName,
  type ReadFormat,
} from '../format'

const PREF_KEY = 'pls.monitor'
const TREND_LEN = 24

interface Pref {
  auto: boolean
  intervalMs: number
}

const defaultPref: Pref = { auto: true, intervalMs: 2000 }

function loadPref(): Pref {
  try {
    const raw = localStorage.getItem(PREF_KEY)
    if (!raw) return defaultPref
    const parsed = JSON.parse(raw) as Partial<Pref>
    return {
      auto: typeof parsed.auto === 'boolean' ? parsed.auto : defaultPref.auto,
      intervalMs:
        typeof parsed.intervalMs === 'number' && parsed.intervalMs >= 250 ? parsed.intervalMs : defaultPref.intervalMs,
    }
  } catch {
    return defaultPref
  }
}

interface WatchValue {
  display: string
  updatedAt: string
  unset: boolean
  trend: number[]
}

/** 行の一意キー。同一アドレスを複数シミュレーターで監視できるため (simulatorId, addr) がキーになる (#98)。 */
function watchKey(e: WatchEntry): string {
  return `${e.simulatorId}\u0000${e.addr}`
}

/** 書式・語数・語順が変わったかどうか。変わっていれば推移グラフを最初から積み直す (#74)。 */
function signature(e: WatchEntry): string {
  return `${e.format}|${e.size}|${e.byteOrder}`
}

/**
 * 監視アドレスの値を一定間隔で読み続ける一覧。
 * ダッシュボードに 1 つだけ置き、クライアント画面の「監視に追加」はここと同じ一覧を共有する。
 * 対象シミュレーター・書式・語数・語順はアドレス単位で持つため、複数シミュレーターを同時監視できる (#98)。
 */
export function DeviceMonitor() {
  const { sims, watch, addWatch, updateWatch, removeWatch } = useAppState()
  const toast = useToast()
  const { t, intl } = useI18n()

  const [pref, setPref] = useState<Pref>(loadPref)
  const [values, setValues] = useState<Record<string, WatchValue>>({})
  const [query, setQuery] = useState('')
  // 追加行も行と同じドロップダウン式 (#98 の流れ)。種別は接続プロトコルのカタログから選ぶ。
  const [newSim, setNewSim] = useState('')
  const [newKind, setNewKind] = useState('D')
  const [newNumber, setNewNumber] = useState('')
  const reading = useRef(false)
  // 推移グラフの系列。state を待たずに追記できるよう ref でも保持する。
  // 書式が変わると系列の意味が変わるので、署名付きで持ち回って不一致時にリセットする (#74)。
  const trendRef = useRef<Record<string, { sig: string; trend: number[] }>>({})

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  // 新規追加時の既定の対象。行で最後に選んだシミュレーター（無ければ最初の起動中）を使う (#98)。
  const [lastSimId, setLastSimId] = useState('')
  // 追加行で選んだシミュレーター。未選択なら lastSimId → 最初の起動中の順。
  const addSimId = running.some((s) => (s.serverId ?? '') === newSim)
    ? newSim
    : running.some((s) => (s.serverId ?? '') === lastSimId)
      ? lastSimId
      : (running[0]?.serverId ?? '')
  const defaultSimId = () => addSimId

  // 追加行の種別選択肢。選択中のシミュレーターのプロトコルに対応するカタログを使用 (#98 のドロップダウン式)。
  const addProtocol = running.find((s) => (s.serverId ?? '') === addSimId)?.protocol ?? ''
  // プロトコル付きで保持し、描画時は一致するものだけを使う（切替直後の不一致カタログを防ぐ）。
  const [catalog, setCatalog] = useState<{ protocol: string; devices: DeviceInfoDto[] }>({ protocol: '', devices: [] })
  useEffect(() => {
    if (!addProtocol) return
    let cancelled = false
    api
      .devices(addProtocol)
      .then((rows) => {
        if (cancelled) return
        setCatalog({ protocol: addProtocol, devices: rows })
        if (!rows.some((d) => d.type === newKind)) setNewKind(rows[0]?.type ?? 'D')
      })
      .catch(() => {
        if (!cancelled) setCatalog({ protocol: addProtocol, devices: [] })
      })
    return () => {
      cancelled = true
    }
    // newKind は選択肢の整合にだけ使うので意図的に依存から外す
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [addProtocol])
  const addDevices = catalog.protocol === addProtocol ? catalog.devices : []

  const patchPref = (p: Partial<Pref>) =>
    setPref((prev) => {
      const next = { ...prev, ...p }
      try {
        localStorage.setItem(PREF_KEY, JSON.stringify(next))
      } catch {
        /* ストレージエラーは無視 */
      }
      return next
    })

  const readAll = useCallback(async () => {
    if (reading.current) return
    reading.current = true
    const stamp = new Date().toLocaleTimeString(intl, { hour12: false })
    const next: Record<string, WatchValue> = {}
    try {
      for (const entry of watch) {
        const key = watchKey(entry)
        const sig = signature(entry)
        const prevTrend = trendRef.current[key]
        const base = prevTrend && prevTrend.sig === sig ? prevTrend.trend : []
        const parsed = parseAddress(entry.addr)
        if (!parsed || !entry.simulatorId || !running.some((s) => (s.serverId ?? '') === entry.simulatorId)) {
          // 対象未設定 / 対象が起動していない行は読まずに「—」(#98)
          next[key] = { display: '—', updatedAt: stamp, unset: true, trend: base }
          continue
        }
        try {
          const snap = await api.readDevice(entry.simulatorId, parsed.type, parsed.address, entry.size)
          const r = interpretBytes(snap.bytes, entry.format, entry.size, entry.byteOrder)
          const trend = r.value === null ? base : [...base, r.value].slice(-TREND_LEN)
          trendRef.current[key] = { sig, trend }
          next[key] = {
            display:
              r.state === 'ok'
                ? r.text
                : r.state === 'short'
                  ? t('dash.monitor.short', { have: snap.bytes.length, need: requiredBytes(entry.format, entry.size) })
                  : t('dash.toast.unset'),
            updatedAt: stamp,
            unset: r.state !== 'ok',
            trend,
          }
        } catch {
          next[key] = { display: '—', updatedAt: stamp, unset: true, trend: base }
        }
      }
      setValues((prev) => ({ ...prev, ...next }))
    } finally {
      reading.current = false
    }
  }, [intl, running, t, watch])

  useEffect(() => {
    if (!pref.auto) return
    void readAll()
    const id = setInterval(() => void readAll(), Math.max(250, pref.intervalMs))
    return () => clearInterval(id)
  }, [pref.auto, pref.intervalMs, readAll])

  const shown = useMemo(
    () => watch.filter((w) => query === '' || w.addr.toUpperCase().includes(query.toUpperCase())),
    [query, watch],
  )

  const onAdd = () => {
    const addr = `${newKind}${newNumber}`.trim().toUpperCase()
    if (!addr || !parseAddress(addr)) {
      toast.push(t('dash.toast.deviceRequired'), 'error')
      return
    }
    if (!addWatch(addr, defaultSimId())) {
      toast.push(t('dash.toast.deviceExists', { addr }), 'warn')
      return
    }
    setNewNumber('')
    toast.push(t('dash.toast.deviceAdded', { addr }), 'success')
  }

  return (
    <Card
      title={t('dash.monitor')}
      actions={
        <>
          <label className="flex items-center gap-1.5 text-xs text-slate-400">
            <input
              type="checkbox"
              checked={pref.auto}
              onChange={(e) => patchPref({ auto: e.target.checked })}
              className="accent-cyan-500"
            />
            {t('dash.monitor.auto')}
          </label>
          <input
            className="field w-20 font-mono"
            value={pref.intervalMs}
            onChange={(e) => patchPref({ intervalMs: Number(e.target.value) || 0 })}
            aria-label={t('dash.monitor.interval')}
          />
          <button className="btn btn-ghost" onClick={() => void readAll()}>
            {t('dash.monitor.refresh')}
          </button>
        </>
      }
    >
      <div className="mb-3 flex flex-wrap items-end gap-2">
        <span className="pb-2 text-xs text-slate-400">{t('dash.monitor.addLabel')}</span>
        <label className="text-xs text-slate-400">
          {t('dash.monitor.col.simulator')}
          <select
            className="field mt-1 block w-44"
            value={addSimId}
            onChange={(e) => setNewSim(e.target.value)}
            aria-label={`${t('dash.monitor.addLabel')} ${t('dash.monitor.col.simulator')}`}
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
          {t('client.kind')}
          <select
            className="field mt-1 block w-24 font-mono"
            value={newKind}
            onChange={(e) => setNewKind(e.target.value)}
            aria-label={`${t('dash.monitor.addLabel')} ${t('client.kind')}`}
          >
            {(addDevices.length > 0 ? addDevices.map((d) => d.type) : [newKind]).map((type) => (
              <option key={type} value={type}>
                {type}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('client.number')}
          <input
            className="field mt-1 block w-24 font-mono"
            placeholder="200"
            value={newNumber}
            onChange={(e) => setNewNumber(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') onAdd()
            }}
            aria-label={`${t('dash.monitor.addLabel')} ${t('client.number')}`}
          />
        </label>
        <span className="pb-2 text-[11px] text-slate-500">{t('dash.monitor.addHint')}</span>
        <button className="btn btn-primary" onClick={onAdd}>
          {t('common.add')}
        </button>
      </div>
      {running.length === 0 && <p className="mb-3 text-[11px] text-warn">{t('client.noSim')}</p>}
      <label className="mb-1 block text-xs text-slate-400">
        {t('dash.monitor.filterLabel')}
        <input
          className="field mt-1 block w-full"
          placeholder={t('dash.monitor.filterPh')}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          aria-label={t('dash.monitor.filterAria')}
        />
      </label>
      <div className="scroll-thin max-h-80 overflow-auto">
        <table className="tbl">
          <thead className="sticky top-0 bg-ink-850">
            <tr>
              <th scope="col">{t('dash.monitor.col.device')}</th>
              <th scope="col">{t('dash.monitor.col.simulator')}</th>
              <th scope="col">{t('dash.monitor.col.format')}</th>
              <th scope="col">{t('dash.monitor.col.value')}</th>
              <th scope="col">{t('dash.monitor.col.trend')}</th>
              <th scope="col">{t('dash.monitor.col.updated')}</th>
              <th scope="col" className="text-right">
                {t('common.actions')}
              </th>
            </tr>
          </thead>
          <tbody>
            {shown.map((entry) => {
              const key = watchKey(entry)
              const v = values[key]
              return (
                <tr key={key}>
                  <td className="font-mono font-semibold text-accent-400">{entry.addr}</td>
                  <td>
                    <select
                      className="field field-sm w-44"
                      value={entry.simulatorId}
                      onChange={(e) => {
                        setLastSimId(e.target.value)
                        updateWatch(entry.simulatorId, entry.addr, { simulatorId: e.target.value })
                      }}
                      aria-label={`${entry.addr} ${t('dash.monitor.col.simulator')}`}
                    >
                      <option value="">-</option>
                      {running.map((s) => (
                        <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                          {s.serverId} ({s.protocol})
                        </option>
                      ))}
                    </select>
                  </td>
                  <td>
                    <div className="flex items-center gap-1">
                      <select
                        className="field field-sm w-20"
                        value={entry.format}
                        onChange={(e) => updateWatch(entry.simulatorId, entry.addr, { format: e.target.value as ReadFormat })}
                        aria-label={`${entry.addr} ${t('dash.monitor.col.format')}`}
                      >
                        {readFormats.map((f) => (
                          <option key={f}>{f}</option>
                        ))}
                      </select>
                      <select
                        className="field field-sm w-14"
                        value={entry.size}
                        onChange={(e) => updateWatch(entry.simulatorId, entry.addr, { size: Number(e.target.value) || 1 })}
                        aria-label={`${entry.addr} ${t('dash.monitor.size')}`}
                      >
                        {[1, 2, 4].map((n) => (
                          <option key={n} value={n}>
                            {n}w
                          </option>
                        ))}
                      </select>
                      <select
                        className="field field-sm w-[10.5rem]"
                        value={entry.byteOrder}
                        onChange={(e) => updateWatch(entry.simulatorId, entry.addr, { byteOrder: e.target.value as ByteOrderName })}
                        aria-label={`${entry.addr} ${t('dash.monitor.order')}`}
                      >
                        {byteOrders.map((o) => (
                          <option key={o} value={o}>
                            {t(byteOrderLabelKeys[o])}
                          </option>
                        ))}
                      </select>
                    </div>
                  </td>
                  <td className={`font-mono ${v?.unset ? 'text-slate-500' : 'text-slate-200'}`}>
                    {v?.display ?? '—'}
                  </td>
                  <td>
                    <Sparkline data={v?.trend ?? []} />
                  </td>
                  <td className="font-mono text-xs text-slate-500">{v?.updatedAt ?? '-'}</td>
                  <td className="text-right">
                    <button
                      className="btn btn-ghost"
                      onClick={() => removeWatch(entry.simulatorId, entry.addr)}
                      title={t('common.delete')}
                      aria-label={t('common.delete')}
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              )
            })}
            {shown.length === 0 && (
              <tr>
                <td colSpan={7} className="py-10 text-center text-slate-500">
                  {t('dash.monitor.empty')}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </Card>
  )
}
