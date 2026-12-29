import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card, Sparkline } from './ui'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import type { WatchEntry } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import { parseAddress } from '../api/address'
import {
  byteOrderLabelKeys,
  byteOrders,
  defaultSizeFor,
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
  /** 監視アドレスを新規追加するときの既定書式。行単位で上書きできる (#74)。 */
  defaultFormat: ReadFormat
}

const defaultPref: Pref = { auto: true, intervalMs: 2000, defaultFormat: 'ushort' }

function loadPref(): Pref {
  try {
    const raw = localStorage.getItem(PREF_KEY)
    if (!raw) return defaultPref
    const parsed = JSON.parse(raw) as Partial<Pref> & { format?: unknown }
    // 旧 `pls.monitor` の `format` は「新規追加時の既定」として引き継ぐ (#74)
    const candidate = parsed.defaultFormat ?? parsed.format
    return {
      auto: typeof parsed.auto === 'boolean' ? parsed.auto : defaultPref.auto,
      intervalMs:
        typeof parsed.intervalMs === 'number' && parsed.intervalMs >= 250 ? parsed.intervalMs : defaultPref.intervalMs,
      defaultFormat: readFormats.includes(candidate as ReadFormat) ? (candidate as ReadFormat) : defaultPref.defaultFormat,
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

/** 書式・語数・語順が変わったかどうか。変わっていれば推移グラフを最初から積み直す (#74)。 */
function signature(e: WatchEntry): string {
  return `${e.format}|${e.size}|${e.byteOrder}`
}

/**
 * 監視アドレスの値を一定間隔で読み続ける一覧。
 * ダッシュボードに 1 つだけ置き、クライアント画面の「監視に追加」はここと同じ一覧を共有する。
 * 書式・語数・語順はアドレス単位で持つため、`int` と `float` を同じ画面で混在して監視できる (#74)。
 */
export function DeviceMonitor() {
  const { sims, watch, addWatch, updateWatch, removeWatch } = useAppState()
  const toast = useToast()
  const { t, intl } = useI18n()

  const [pref, setPref] = useState<Pref>(loadPref)
  const [values, setValues] = useState<Record<string, WatchValue>>({})
  const [query, setQuery] = useState('')
  const [newAddr, setNewAddr] = useState('')
  const [target, setTarget] = useState('')
  const reading = useRef(false)
  // 推移グラフの系列。state を待たずに追記できるよう ref でも保持する。
  // 書式が変わると系列の意味が変わるので、署名付きで持ち回って不一致時にリセットする (#74)。
  const trendRef = useRef<Record<string, { sig: string; trend: number[] }>>({})

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const targetId =
    target !== '' && running.some((s) => (s.serverId ?? '') === target) ? target : (running[0]?.serverId ?? '')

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
    if (!targetId || reading.current) return
    reading.current = true
    const stamp = new Date().toLocaleTimeString(intl, { hour12: false })
    const next: Record<string, WatchValue> = {}
    try {
      for (const entry of watch) {
        const addr = entry.addr
        const sig = signature(entry)
        const prevTrend = trendRef.current[addr]
        const base = prevTrend && prevTrend.sig === sig ? prevTrend.trend : []
        const parsed = parseAddress(addr)
        if (!parsed) {
          next[addr] = { display: '—', updatedAt: stamp, unset: true, trend: base }
          continue
        }
        try {
          const snap = await api.readDevice(targetId, parsed.type, parsed.address, entry.size)
          const r = interpretBytes(snap.bytes, entry.format, entry.size, entry.byteOrder)
          const trend = r.value === null ? base : [...base, r.value].slice(-TREND_LEN)
          trendRef.current[addr] = { sig, trend }
          next[addr] = {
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
          next[addr] = { display: '—', updatedAt: stamp, unset: true, trend: base }
        }
      }
      setValues((prev) => ({ ...prev, ...next }))
    } finally {
      reading.current = false
    }
  }, [intl, t, targetId, watch])

  useEffect(() => {
    if (!pref.auto || !targetId) return
    void readAll()
    const id = setInterval(() => void readAll(), Math.max(250, pref.intervalMs))
    return () => clearInterval(id)
  }, [pref.auto, pref.intervalMs, readAll, targetId])

  const shown = useMemo(
    () => watch.filter((w) => query === '' || w.addr.toUpperCase().includes(query.toUpperCase())),
    [query, watch],
  )

  const onAdd = () => {
    const addr = newAddr.trim().toUpperCase()
    if (!addr || !parseAddress(addr)) {
      toast.push(t('dash.toast.deviceRequired'), 'error')
      return
    }
    if (!addWatch(addr, pref.defaultFormat)) {
      toast.push(t('dash.toast.deviceExists', { addr }), 'warn')
      return
    }
    setNewAddr('')
    toast.push(t('dash.toast.deviceAdded', { addr }), 'success')
  }

  return (
    <Card
      title={t('dash.monitor')}
      actions={
        <>
          <label className="text-xs text-slate-400">
            {t('client.simulator')}
            <select className="field ml-2 w-40" value={targetId} onChange={(e) => setTarget(e.target.value)}>
              {running.length === 0 && <option value="">-</option>}
              {running.map((s) => (
                <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                  {s.serverId} ({s.protocol})
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('dash.monitor.defaultFormat')}
            <select
              className="field ml-2 w-24"
              value={pref.defaultFormat}
              onChange={(e) => patchPref({ defaultFormat: e.target.value as ReadFormat })}
            >
              {readFormats.map((f) => (
                <option key={f}>{f}</option>
              ))}
            </select>
          </label>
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
          <button className="btn btn-ghost" onClick={() => void readAll()} disabled={!targetId}>
            {t('dash.monitor.refresh')}
          </button>
        </>
      }
    >
      <div className="mb-3 flex flex-wrap items-end gap-2">
        <label className="text-xs text-slate-400">
          {t('dash.monitor.addLabel')}
          <input
            className="field mt-1 block w-32 font-mono"
            placeholder="D200"
            value={newAddr}
            onChange={(e) => setNewAddr(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') onAdd()
            }}
            aria-label={t('dash.monitor.addAria')}
          />
        </label>
        <span className="pb-2 text-[11px] text-slate-500">
          {t('dash.monitor.addHint', { format: pref.defaultFormat, size: defaultSizeFor(pref.defaultFormat) })}
        </span>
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
              const v = values[entry.addr]
              return (
                <tr key={entry.addr}>
                  <td className="font-mono font-semibold text-accent-400">{entry.addr}</td>
                  <td>
                    <div className="flex items-center gap-1">
                      <select
                        className="field field-sm w-20"
                        value={entry.format}
                        onChange={(e) => updateWatch(entry.addr, { format: e.target.value as ReadFormat })}
                        aria-label={`${entry.addr} ${t('dash.monitor.col.format')}`}
                      >
                        {readFormats.map((f) => (
                          <option key={f}>{f}</option>
                        ))}
                      </select>
                      <select
                        className="field field-sm w-14"
                        value={entry.size}
                        onChange={(e) => updateWatch(entry.addr, { size: Number(e.target.value) || 1 })}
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
                        onChange={(e) => updateWatch(entry.addr, { byteOrder: e.target.value as ByteOrderName })}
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
                      onClick={() => removeWatch(entry.addr)}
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
                <td colSpan={6} className="py-10 text-center text-slate-500">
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
