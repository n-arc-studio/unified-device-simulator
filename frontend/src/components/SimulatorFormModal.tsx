import { useEffect, useRef, useState } from 'react'
import { Modal } from './Modal'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import type { ProtocolDto, SeriesDto, StartSimulatorRequest } from '../api/types'
import {
  equipmentKey,
  equipmentLabel,
  equipmentOptions,
  findSeriesRow,
  formatOptions,
} from './simulator-form-model'

/** 新規作成と既存設定の編集で共有するフォームの初期値。 */
export interface SimulatorFormValues {
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
}

/**
 * シミュレータ 1 台分の設定フォーム。
 * 「＋ 新規」と行ごとの「設定を変更」で同一の UI を使う (#33)。
 *
 * 選択は設備 / プロトコル / フォーマットの 3 軸で出す。カタログの series 名に
 * 埋め込まれていた設備とフォーマットを分解し（`simulator-form-model.ts`）、
 * 送信時は元の series 名へ戻すため API・保存形式は変わらない。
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
  const [rows, setRows] = useState<SeriesDto[]>([])
  const [equipment, setEquipment] = useState('')
  const [isBinary, setIsBinary] = useState(true)
  const [port, setPort] = useState(String(initial?.tcp ?? available[0]?.defaultPort ?? 5000))
  const [udp, setUdp] = useState(initial?.udp != null)
  const [busy, setBusy] = useState(false)

  // 初回は初期値を尊重し、プロトコルを切り替えたときだけ既定ポートへ追従させる。
  const firstRunRef = useRef(true)
  const appliedRowRef = useRef<string | null>(null)

  useEffect(() => {
    let cancelled = false
    const isFirst = firstRunRef.current
    firstRunRef.current = false

    api
      .series(protocol)
      .then((fetched) => {
        if (cancelled) return
        setRows(fetched)
        const initialRow = isFirst && initial?.series ? fetched.find((r) => r.name === initial.series) : undefined
        const target = initialRow ?? fetched[0]
        if (target) {
          setEquipment(equipmentKey(target.name))
          setIsBinary(target.isBinary)
          if (!isFirst) setPort(String(target.defaultPort))
        }
      })
      .catch(() => {
        if (!cancelled) setRows([])
      })

    return () => {
      cancelled = true
    }
    // initial はマウント時のみ使う（編集ダイアログは initial ごとに再マウントされる）。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [protocol])

  const selectedRow = findSeriesRow(rows, equipment, isBinary)
  const equipments = equipmentOptions(rows)
  const formats = formatOptions(rows, equipment)

  // 設備 / フォーマットの選択変更で、既定ポートをその組み合わせのものへ追従させる。
  useEffect(() => {
    if (!selectedRow || appliedRowRef.current === selectedRow.name) return
    if (appliedRowRef.current !== null) setPort(String(selectedRow.defaultPort))
    appliedRowRef.current = selectedRow.name
  }, [selectedRow])

  const udpPort = (Number(port) || 0) + 100
  // カタログの transports に UDP を含まないプロトコルでは UDP 項目を出さない。
  const supportsUdp = (available.find((p) => p.id === protocol)?.transports ?? []).includes('UDP')

  const submit = () => {
    if (!selectedRow) return
    setBusy(true)
    onSubmit({
      protocol,
      series: selectedRow.name,
      tcp: Number(port) || null,
      udp: udp && supportsUdp ? udpPort : null,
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
          <button className="btn btn-primary" onClick={submit} disabled={busy || !selectedRow}>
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
          {t('common.equipment')}
          <select
            className="field mt-1 w-full"
            value={equipment}
            disabled={equipments.length === 0}
            onChange={(e) => {
              setEquipment(e.target.value)
              // 新しい設備で使えないフォーマットが残らないよう、最初の利用可能フォーマットへ戻す。
              setIsBinary(formatOptions(rows, e.target.value)[0] ?? true)
            }}
          >
            {equipments.map((key) => (
              <option key={key} value={key}>
                {equipmentLabel(key)}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('common.format')}
          <select
            className="field mt-1 w-full"
            value={isBinary ? 'binary' : 'ascii'}
            disabled={formats.length <= 1}
            onChange={(e) => setIsBinary(e.target.value === 'binary')}
          >
            {formats.map((binary) => (
              <option key={binary ? 'binary' : 'ascii'} value={binary ? 'binary' : 'ascii'}>
                {binary ? t('common.format.binary') : t('common.format.ascii')}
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
      </div>
      <p className="mt-3 text-[11px] leading-relaxed text-slate-500">
        {t('dash.new.hintBefore')}
        <code className="font-mono text-accent-400">--port --series</code>
        {t('dash.new.hintAfter')}
      </p>
    </Modal>
  )
}
