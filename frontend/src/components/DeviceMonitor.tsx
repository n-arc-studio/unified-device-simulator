import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card, Sparkline } from './ui'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import { parseAddress } from '../api/address'
import { formatWord, readFormats, type ReadFormat } from '../format'

const PREF_KEY = 'pls.monitor'
const TREND_LEN = 24

interface Pref {
  auto: boolean
  intervalMs: number
  format: ReadFormat
}

const defaultPref: Pref = { auto: true, intervalMs: 2000, format: 'short' }

function loadPref(): Pref {
  try {
    const raw = localStorage.getItem(PREF_KEY)
    if (!raw) return defaultPref
    const parsed = JSON.parse(raw) as Partial<Pref>
    return {
      auto: typeof parsed.auto === 'boolean' ? parsed.auto : defaultPref.auto,
      intervalMs:
        typeof parsed.intervalMs === 'number' && parsed.intervalMs >= 250 ? parsed.intervalMs : defaultPref.intervalMs,
      format: readFormats.includes(parsed.format as ReadFormat) ? (parsed.format as ReadFormat) : defaultPref.format,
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

/**
 * 監視アドレスの値を一定間隔で読み続ける一覧。
 * ダッシュボードに 1 つだけ置き、クライアント画面の「監視に追加」はここと同じ一覧を共有する。
 */
export function DeviceMonitor() {
  const { sims, watch, addWatch, removeWatch } = useAppState()
  const toast = useToast()
  const { t, intl } = useI18n()

  const [pref, setPref] = useState<Pref>(loadPref)
  const [values, setValues] = useState<Record<string, WatchValue>>({})
  const [query, setQuery] = useState('')
  const [newAddr, setNewAddr] = useState('')
  const [target, setTarget] = useState('')
  const reading = useRef(false)
  // 推移グラフの系列。state を待たずに追記できるよう ref でも保持する。
  const trendRef = useRef<Record<string, number[]>>({})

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
      for (const raw of watch) {
        const parsed = parseAddress(raw)
        if (!parsed) {
          next[raw] = { display: '—', updatedAt: stamp, unset: true, trend: trendRef.current[raw] ?? [] }
          continue
        }
        try {
          const snap = await api.readDevice(targetId, parsed.type, parsed.address)
          const unset = snap.bytes.length === 0
          const trend = [...(trendRef.current[raw] ?? []), snap.word ?? 0].slice(-TREND_LEN)
          trendRef.current[raw] = trend
          next[raw] = {
            display: unset ? t('dash.toast.unset') : formatWord(snap.word, snap.bytes, pref.format),
            updatedAt: stamp,
            unset,
            trend,
          }
        } catch {
          next[raw] = { display: '—', updatedAt: stamp, unset: true, trend: trendRef.current[raw] ?? [] }
        }
      }
      setValues((prev) => ({ ...prev, ...next }))
    } finally {
      reading.current = false
    }
  }, [intl, pref.format, t, targetId, watch])

  useEffect(() => {
    if (!pref.auto || !targetId) return
    void readAll()
    const id = setInterval(() => void readAll(), Math.max(250, pref.intervalMs))
    return () => clearInterval(id)
  }, [pref.auto, pref.intervalMs, readAll, targetId])

  const shown = useMemo(
    () => watch.filter((w) => query === '' || w.toUpperCase().includes(query.toUpperCase())),
    [query, watch],
  )

  const onAdd = () => {
    const addr = newAddr.trim().toUpperCase()
    if (!addr || !parseAddress(addr)) {
      toast.push(t('dash.toast.deviceRequired'), 'error')
      return
    }
    if (!addWatch(addr)) {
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
            {t('client.format')}
            <select
              className="field ml-2 w-24"
              value={pref.format}
              onChange={(e) => patchPref({ format: e.target.value as ReadFormat })}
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
              <th scope="col">{t('dash.monitor.col.value')}</th>
              <th scope="col">{t('dash.monitor.col.trend')}</th>
              <th scope="col">{t('dash.monitor.col.updated')}</th>
              <th scope="col" className="text-right">
                {t('common.actions')}
              </th>
            </tr>
          </thead>
          <tbody>
            {shown.map((addr) => {
              const v = values[addr]
              return (
                <tr key={addr}>
                  <td className="font-mono font-semibold text-accent-400">{addr}</td>
                  <td className={`font-mono ${v?.unset ? 'text-slate-500' : 'text-slate-200'}`}>{v?.display ?? '—'}</td>
                  <td>
                    <Sparkline data={v?.trend ?? []} />
                  </td>
                  <td className="font-mono text-xs text-slate-500">{v?.updatedAt ?? '-'}</td>
                  <td className="text-right">
                    <button
                      className="btn btn-ghost"
                      onClick={() => removeWatch(addr)}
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
                <td colSpan={5} className="py-10 text-center text-slate-500">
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
