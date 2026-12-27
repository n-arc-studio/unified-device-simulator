import { useEffect, useRef, useState } from 'react'
import { Modal } from './Modal'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import type { ProtocolDto, StartSimulatorRequest } from '../api/types'

/** 新規作成と既存設定の編集で共有するフォームの初期値。 */
export interface SimulatorFormValues {
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  scenario: string | null
}

/**
 * シミュレータ 1 台分の設定フォーム。
 * 「＋ 新規」と行ごとの「設定を変更」で同一の UI を使う (#33)。
 */
export function SimulatorFormModal({
  protocols,
  title,
  submitLabel,
  initial,
  onClose,
  onSubmit,
}: {
  protocols: ProtocolDto[]
  title: string
  submitLabel: string
  initial?: SimulatorFormValues
  onClose: () => void
  onSubmit: (req: StartSimulatorRequest) => void
}) {
  const { t } = useI18n()
  const available = protocols.filter((p) => p.simulatorAvailable)
  const [protocol, setProtocol] = useState(initial?.protocol ?? (available[0]?.id ?? 'mitsubishi'))
  const [series, setSeries] = useState<string[]>([])
  const [seriesName, setSeriesName] = useState(initial?.series ?? '')
  const [port, setPort] = useState(String(initial?.tcp ?? available[0]?.defaultPort ?? 5000))
  const [udp, setUdp] = useState(initial?.udp != null)
  const [scenario, setScenario] = useState(initial?.scenario ?? '')
  const [busy, setBusy] = useState(false)

  // 初回は初期値を尊重し、プロトコルを切り替えたときだけ既定ポートへ追従させる。
  const firstRunRef = useRef(true)

  useEffect(() => {
    let cancelled = false
    const isFirst = firstRunRef.current
    firstRunRef.current = false

    api
      .series(protocol)
      .then((rows) => {
        if (cancelled) return
        const names = rows.map((r) => r.name)
        setSeries(names)
        setSeriesName((prev) => (prev !== '' && names.includes(prev) ? prev : (names[0] ?? '')))
        if (!isFirst && rows[0]) setPort(String(rows[0].defaultPort))
      })
      .catch(() => {
        if (!cancelled) setSeries([])
      })

    return () => {
      cancelled = true
    }
  }, [protocol])

  const udpPort = (Number(port) || 0) + 100
  // カタログの transports に UDP を含まないプロトコルでは UDP 項目を出さない。
  const supportsUdp = (available.find((p) => p.id === protocol)?.transports ?? []).includes('UDP')

  const submit = () => {
    setBusy(true)
    onSubmit({
      protocol,
      series: seriesName === '' ? null : seriesName,
      tcp: Number(port) || null,
      udp: udp && supportsUdp ? udpPort : null,
      scenario: scenario.trim() === '' ? null : scenario.trim(),
    })
  }

  return (
    <Modal
      title={title}
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-ghost" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button className="btn btn-primary" onClick={submit} disabled={busy}>
            {busy && <span className="spinner" aria-hidden="true" />}
            {submitLabel}
          </button>
        </>
      }
    >
      <div className="grid grid-cols-2 gap-3">
        <label className="text-xs text-slate-400">
          {t('common.protocol')}
          <select className="field mt-1 w-full" value={protocol} onChange={(e) => setProtocol(e.target.value)}>
            {available.map((p) => (
              <option key={p.id} value={p.id}>
                {p.displayName}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('common.series')}
          <select className="field mt-1 w-full" value={seriesName} onChange={(e) => setSeriesName(e.target.value)}>
            {seriesName === '' && <option value="">-</option>}
            {series.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('common.port')}
          <input
            className="field mt-1 w-full font-mono"
            inputMode="numeric"
            value={port}
            onChange={(e) => setPort(e.target.value)}
          />
        </label>
        {supportsUdp && (
          <div className="flex items-end pb-1">
            <label className="flex items-center gap-1.5 text-xs text-slate-400">
              <input type="checkbox" checked={udp} onChange={(e) => setUdp(e.target.checked)} className="accent-cyan-500" />
              UDP ({udpPort})
            </label>
          </div>
        )}
        <label className="col-span-2 text-xs text-slate-400">
          {t('dash.new.scenario')}
          <input
            className="field mt-1 w-full font-mono"
            placeholder="examples/scenario-timer.json"
            value={scenario}
            onChange={(e) => setScenario(e.target.value)}
          />
        </label>
      </div>
      <p className="mt-3 text-[11px] leading-relaxed text-slate-500">
        {t('dash.new.hintBefore')}
        <code className="font-mono text-accent-400">--port --series --scenario</code>
        {t('dash.new.hintAfter')}
      </p>
    </Modal>
  )
}
