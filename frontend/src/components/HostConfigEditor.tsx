import { Fragment, useMemo, useState } from 'react'
import { Card } from './ui'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import { api } from '../api/client'
import { dynamicModes } from '../api/types'
import type { DynamicMode, DynamicRuleDto } from '../api/types'
import type { TKey } from '../i18n/dict'
import { DynamicsEditor } from './DynamicsEditor'
import { pickDefaultDeviceType } from './dynamics-model'
import { useDeviceTypes } from '../use-device-types'

/**
 * 設定行 1 件分のダイナミクス編集。
 * 行のプロトコルに応じた実在デバイス種別をカタログから取り、種別ピッカーの選択肢にする。
 */
function HostDynamicsEditor({
  protocol,
  series,
  rules,
  onChange,
}: {
  protocol: string
  series: string | null
  rules: DynamicRuleDto[]
  onChange: (next: DynamicRuleDto[]) => void
}) {
  const deviceTypes = useDeviceTypes(protocol, series)
  return (
    <DynamicsEditor
      rules={rules}
      onChange={onChange}
      defaultType={pickDefaultDeviceType(protocol, deviceTypes)}
      deviceTypes={deviceTypes}
    />
  )
}

/**
 * simulator.json の設定モデル。
 * src/UnifiedDeviceSimulator.Hosting/HostConfig.cs と 1:1 で対応する。
 */
interface SimEntry {
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  scenario: string | null
  dynamics: DynamicRuleDto[]
}

interface HostConfigModel {
  simulators: SimEntry[]
  scenario: string | null
  api: { enabled: boolean; port: number }
  logging: { level: string }
  opcua: { enabled: boolean; port: number; range: number; pkiRoot: string | null }
}

const logLevels = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical', 'None']

const defaultModel: HostConfigModel = {
  simulators: [{ protocol: 'mitsubishi', series: null, tcp: 5000, udp: null, scenario: null, dynamics: [] }],
  scenario: null,
  api: { enabled: true, port: 8080 },
  logging: { level: 'Information' },
  opcua: { enabled: true, port: 4840, range: 100, pkiRoot: null },
}

function msg(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/** 数値入力を「未指定」と「不正値」を区別して解釈する。空欄は null。 */
function toPort(raw: string): number | null {
  if (raw.trim() === '') return null
  const n = Number(raw)
  return Number.isFinite(n) ? Math.trunc(n) : Number.NaN
}

/** null と空文字と空配列を落として書き出す。JSON を人が読むため。 */
function prune<T extends object>(o: T): Partial<T> {
  const out: Record<string, unknown> = {}
  for (const [k, v] of Object.entries(o)) {
    if (v === null || v === undefined || v === '') continue
    if (Array.isArray(v) && v.length === 0) continue
    out[k] = v
  }
  return out as Partial<T>
}

function serialize(m: HostConfigModel): string {
  return `${JSON.stringify(
    {
      simulators: m.simulators.map((s) =>
        prune({ ...s, dynamics: s.dynamics.map((r) => prune(r)) }),
      ),
      ...prune({ scenario: m.scenario }),
      api: m.api,
      logging: m.logging,
      opcua: prune(m.opcua),
    },
    null,
    2,
  )}\n`
}

/** `simulators[].dynamics` をフォームが扱える形へ落とす。type/address を欠く要素は捨てる。 */
function dynRules(v: unknown): DynamicRuleDto[] {
  if (!Array.isArray(v)) return []
  const num = (raw: unknown, fallback: number): number =>
    typeof raw === 'number' && Number.isFinite(raw) ? raw : fallback
  const out: DynamicRuleDto[] = []
  for (const item of v) {
    if (typeof item !== 'object' || item === null) continue
    const r = item as Record<string, unknown>
    if (typeof r.type !== 'string' || r.type === '') continue
    if (typeof r.address !== 'number' || !Number.isFinite(r.address)) continue
    const mode = dynamicModes.includes(r.mode as DynamicMode) ? (r.mode as DynamicMode) : 'increment'
    out.push({
      id: typeof r.id === 'string' && r.id !== '' ? r.id : null,
      type: r.type,
      address: Math.trunc(r.address),
      mode,
      intervalMs: Math.max(1, num(r.intervalMs, 1000)),
      step: num(r.step, 1),
      min: num(r.min, 0),
      max: num(r.max, 9999),
      wrap: r.wrap === false ? false : true,
      format: typeof r.format === 'string' && r.format !== '' ? r.format : null,
      values: Array.isArray(r.values) ? r.values.filter((n): n is number => typeof n === 'number' && Number.isFinite(n)) : [],
      periodMs: Math.max(1, num(r.periodMs, 10000)),
      initial: typeof r.initial === 'number' && Number.isFinite(r.initial) ? r.initial : null,
      enabled: r.enabled === false ? false : true,
    })
  }
  return out
}

/** 読み込んだ JSON に既定値を補い、フォーム側で扱える形へ揃える。 */
function normalize(input: unknown): HostConfigModel {
  const src = (input ?? {}) as Record<string, unknown>
  const rows = Array.isArray(src.simulators) ? src.simulators : []
  const apiRaw = (src.api ?? {}) as Record<string, unknown>
  const logRaw = (src.logging ?? {}) as Record<string, unknown>
  const uaRaw = (src.opcua ?? {}) as Record<string, unknown>
  const str = (v: unknown): string | null => (typeof v === 'string' && v !== '' ? v : null)
  const num = (v: unknown): number | null => (typeof v === 'number' && Number.isFinite(v) ? v : null)
  const bool = (v: unknown, fallback: boolean): boolean => (typeof v === 'boolean' ? v : fallback)

  return {
    simulators: rows.map((r) => {
      const row = (r ?? {}) as Record<string, unknown>
      return {
        protocol: typeof row.protocol === 'string' ? row.protocol : 'mitsubishi',
        series: str(row.series),
        tcp: num(row.tcp),
        udp: num(row.udp),
        scenario: str(row.scenario),
        dynamics: dynRules(row.dynamics),
      }
    }),
    scenario: str(src.scenario),
    api: { enabled: bool(apiRaw.enabled, true), port: num(apiRaw.port) ?? 8080 },
    logging: { level: typeof logRaw.level === 'string' ? logRaw.level : 'Information' },
    opcua: {
      enabled: bool(uaRaw.enabled, true),
      port: num(uaRaw.port) ?? 4840,
      range: num(uaRaw.range) ?? 100,
      pkiRoot: str(uaRaw.pkiRoot),
    },
  }
}

/** HostConfig.cs が読み取るキーのみ。ここ以外にあるキーは C# 側で黙って無視される。 */
const knownKeys: Record<string, readonly string[]> = {
  '': ['simulators', 'scenario', 'api', 'logging', 'opcua'],
  simulators: ['protocol', 'series', 'tcp', 'udp', 'scenario', 'dynamics'],
  api: ['enabled', 'port'],
  logging: ['level'],
  opcua: ['enabled', 'port', 'range', 'pkiRoot'],
}

/** 未知キーを `simulators.typo` のようなパスで拾う。配列要素は同じスキーマを共有する。 */
function unknownKeys(input: unknown): string[] {
  const found = new Set<string>()
  const walk = (node: unknown, path: string) => {
    if (Array.isArray(node)) {
      for (const item of node) walk(item, path)
      return
    }
    if (typeof node !== 'object' || node === null) return
    const known = knownKeys[path]
    if (!known) return
    for (const [key, value] of Object.entries(node)) {
      if (!known.includes(key)) {
        found.add(path ? `${path}.${key}` : key)
      } else {
        walk(value, path ? `${path}.${key}` : key)
      }
    }
  }
  walk(input, '')
  return [...found].sort()
}

interface SchemaRow {
  field: string
  type: string
  required: boolean
  defaultValue: string
  desc: TKey
}

/** HostConfig.cs の JSON プロパティと 1:1 のリファレンス。 */
const schemaRows: SchemaRow[] = [
  { field: 'simulators', type: 'array', required: true, defaultValue: '[]', desc: 'cli.headless.doc.simulators' },
  {
    field: 'simulators[].protocol',
    type: 'string',
    required: false,
    defaultValue: '"mitsubishi"',
    desc: 'cli.headless.doc.protocol',
  },
  {
    field: 'simulators[].series',
    type: 'string',
    required: false,
    defaultValue: 'null',
    desc: 'cli.headless.doc.series',
  },
  { field: 'simulators[].tcp', type: 'number', required: false, defaultValue: 'null', desc: 'cli.headless.doc.tcp' },
  { field: 'simulators[].udp', type: 'number', required: false, defaultValue: 'null', desc: 'cli.headless.doc.udp' },
  {
    field: 'simulators[].scenario',
    type: 'string',
    required: false,
    defaultValue: 'null',
    desc: 'cli.headless.doc.simScenario',
  },
  {
    field: 'simulators[].dynamics',
    type: 'array',
    required: false,
    defaultValue: '[]',
    desc: 'cli.headless.doc.dynamics',
  },
  { field: 'scenario', type: 'string', required: false, defaultValue: 'null', desc: 'cli.headless.doc.scenario' },
  {
    field: 'api.enabled',
    type: 'boolean',
    required: false,
    defaultValue: 'true',
    desc: 'cli.headless.doc.apiEnabled',
  },
  { field: 'api.port', type: 'number', required: false, defaultValue: '8080', desc: 'cli.headless.doc.apiPort' },
  {
    field: 'logging.level',
    type: 'string',
    required: false,
    defaultValue: '"Information"',
    desc: 'cli.headless.doc.level',
  },
  {
    field: 'opcua.enabled',
    type: 'boolean',
    required: false,
    defaultValue: 'true',
    desc: 'cli.headless.doc.uaEnabled',
  },
  { field: 'opcua.port', type: 'number', required: false, defaultValue: '4840', desc: 'cli.headless.doc.uaPort' },
  { field: 'opcua.range', type: 'number', required: false, defaultValue: '100', desc: 'cli.headless.doc.uaRange' },
  {
    field: 'opcua.pkiRoot',
    type: 'string',
    required: false,
    defaultValue: 'null',
    desc: 'cli.headless.doc.uaPki',
  },
]

/**
 * ヘッドレス設定 simulator.json のエディタ。
 * フォームと JSON を双方向に同期し、起動コマンドと設定項目の一覧を添えて「書き方」を説明する。
 */
export function HostConfigEditor() {
  const { protocols, sims, refresh } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const [mode, setMode] = useState<'form' | 'json'>('form')
  const [model, setModel] = useState<HostConfigModel>(defaultModel)
  const [dynRow, setDynRow] = useState<number | null>(null)
  const [raw, setRaw] = useState(() => serialize(defaultModel))
  const [jsonError, setJsonError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const updateModel = (next: HostConfigModel) => {
    setModel(next)
    setRaw(serialize(next))
    setJsonError(null)
  }

  const onRawChange = (text: string) => {
    setRaw(text)
    try {
      setModel(normalize(JSON.parse(text) as unknown))
      setJsonError(null)
    } catch (e) {
      setJsonError(msg(e))
    }
  }

  const patchSim = (index: number, p: Partial<SimEntry>) =>
    updateModel({ ...model, simulators: model.simulators.map((s, i) => (i === index ? { ...s, ...p } : s)) })

  const addSim = () =>
    updateModel({
      ...model,
      simulators: [
        ...model.simulators,
        { protocol: 'mitsubishi', series: null, tcp: null, udp: null, scenario: null, dynamics: [] },
      ],
    })

  const removeSim = (index: number) => {
    setDynRow(null)
    updateModel({ ...model, simulators: model.simulators.filter((_, i) => i !== index) })
  }

  // --- 検証 --------------------------------------------------------------
  const issues = useMemo(() => {
    const errors: string[] = []
    const warnings: string[] = []

    if (jsonError) {
      errors.push(t('cli.headless.err.json', { msg: jsonError }))
      return { errors, warnings }
    }

    let parsed: unknown
    try {
      parsed = JSON.parse(raw)
    } catch (e) {
      errors.push(t('cli.headless.err.json', { msg: msg(e) }))
      return { errors, warnings }
    }

    const unknown = unknownKeys(parsed)
    if (unknown.length > 0) warnings.push(t('cli.headless.warn.unknown', { keys: unknown.join(', ') }))

    if (model.simulators.length === 0) errors.push(t('cli.headless.err.empty'))

    const ports = new Map<number, number>()
    model.simulators.forEach((s, i) => {
      const label = t('cli.headless.simLabel', { n: i + 1 })
      const proto = protocols.find((p) => p.id === s.protocol)
      if (!proto) {
        errors.push(`${label}: ${t('cli.headless.err.protocol', { v: s.protocol })}`)
      } else if (!proto.simulatorAvailable) {
        errors.push(`${label}: ${t('cli.headless.err.unavailable', { v: proto.displayName })}`)
      }
      if (s.series && proto && proto.series.length > 0 && !proto.series.includes(s.series)) {
        errors.push(`${label}: ${t('cli.headless.err.series', { v: s.series })}`)
      }
      for (const [field, value] of [
        ['tcp', s.tcp],
        ['udp', s.udp],
      ] as const) {
        if (value === null) continue
        if (!Number.isInteger(value) || value < 1 || value > 65535) {
          errors.push(`${label}: ${t('cli.headless.err.port', { v: `${field}=${value}` })}`)
        } else if (field === 'tcp') {
          ports.set(value, (ports.get(value) ?? 0) + 1)
        }
      }
    })
    for (const [port, count] of ports) {
      if (count > 1) warnings.push(t('cli.headless.warn.dupPort', { v: port }))
    }

    if (model.api.enabled && (model.api.port < 1 || model.api.port > 65535)) {
      errors.push(t('cli.headless.err.port', { v: `api.port=${model.api.port}` }))
    }
    if (!logLevels.includes(model.logging.level)) {
      errors.push(t('cli.headless.err.level', { v: model.logging.level }))
    }
    if (model.opcua.port < 0 || model.opcua.port > 65535) {
      errors.push(t('cli.headless.err.port', { v: `opcua.port=${model.opcua.port}` }))
    }
    if (model.opcua.range < 1) {
      errors.push(t('cli.headless.err.range'))
    }

    return { errors, warnings }
  }, [jsonError, model, protocols, raw, t])

  // --- アクション --------------------------------------------------------
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(raw)
      toast.push(t('cli.headless.toast.copied'), 'success')
    } catch {
      toast.push(t('cli.headless.toast.copyFailed', { msg: msg(new Error('clipboard')) }), 'error')
    }
  }

  const download = () => {
    const url = URL.createObjectURL(new Blob([raw], { type: 'application/json' }))
    const a = document.createElement('a')
    a.href = url
    a.download = 'simulator.json'
    a.click()
    URL.revokeObjectURL(url)
    toast.push(t('cli.headless.toast.downloaded'), 'success')
  }

  const fromRunning = () => {
    const running = sims.filter((s) => s.running)
    if (running.length === 0) {
      toast.push(t('cli.headless.toast.fromRunningEmpty'), 'warn')
      return
    }
    updateModel({
      ...model,
      simulators: running.map((s) => ({
        protocol: s.protocol,
        series: s.series,
        tcp: s.tcp,
        udp: s.udp,
        scenario: null,
        dynamics: [],
      })),
    })
    toast.push(t('cli.headless.toast.fromRunning', { n: running.length }), 'success')
  }

  const launch = async () => {
    if (issues.errors.length > 0) return
    setBusy(true)
    let n = 0
    let failed: string | null = null
    for (const s of model.simulators) {
      try {
        await api.startSimulator({
          protocol: s.protocol,
          series: s.series,
          tcp: s.tcp,
          udp: s.udp,
          scenario: s.scenario,
          dynamics: s.dynamics.length > 0 ? s.dynamics : undefined,
        })
        n++
      } catch (e) {
        failed = msg(e)
      }
    }
    setBusy(false)
    void refresh()
    if (failed) {
      toast.push(t('cli.headless.toast.launchFailed', { msg: failed }), 'error')
    }
    if (n > 0) toast.push(t('cli.headless.toast.launched', { n }), 'success')
  }

  const available = protocols.filter((p) => p.simulatorAvailable)
  const supportsUdp = (id: string) => (protocols.find((p) => p.id === id)?.transports ?? []).includes('UDP')
  const seriesOf = (id: string): string[] => protocols.find((p) => p.id === id)?.series ?? []

  return (
    <>
      <Card
        title={t('cli.headless.title')}
        actions={
          <div className="flex gap-1" role="group" aria-label={t('cli.headless.mode')}>
            <button
              className={`btn ${mode === 'form' ? 'btn-primary' : 'btn-ghost'}`}
              onClick={() => setMode('form')}
              aria-pressed={mode === 'form'}
            >
              {t('cli.headless.modeForm')}
            </button>
            <button
              className={`btn ${mode === 'json' ? 'btn-primary' : 'btn-ghost'}`}
              onClick={() => setMode('json')}
              aria-pressed={mode === 'json'}
            >
              {t('cli.headless.modeJson')}
            </button>
          </div>
        }
      >
        <p className="mb-2 text-xs text-slate-500">{t('cli.headless.desc')}</p>
        <div className="mb-4 rounded-md border border-line bg-ink-900 p-3">
          <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.headless.usage')}</div>
          <code className="block break-all font-mono text-xs text-accent-400">
            UnifiedDeviceSimulator.Web --config simulator.json
          </code>
        </div>

        {mode === 'form' ? (
          <div className="space-y-4">
            <div>
              <div className="mb-2 flex items-center justify-between">
                <span className="text-sm font-semibold text-slate-200">
                  {t('cli.headless.simulators')}
                  <span className="ml-1 font-mono text-xs text-slate-500">({model.simulators.length})</span>
                </span>
                <button className="btn btn-ghost" onClick={addSim}>
                  {t('cli.headless.addSim')}
                </button>
              </div>
              <div className="scroll-thin overflow-x-auto">
                <table className="tbl">
                  <thead>
                    <tr>
                      <th>{t('common.protocol')}</th>
                      <th>{t('common.series')}</th>
                      <th className="w-24">{t('cli.headless.col.tcp')}</th>
                      <th className="w-24">{t('cli.headless.col.udp')}</th>
                      <th>{t('dash.new.scenario')}</th>
                      <th className="w-32">{t('dyn.title')}</th>
                      <th className="text-right">{t('common.actions')}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {model.simulators.map((s, i) => (
                      <Fragment key={i}>
                        <tr>
                        <td>
                          <select
                            className="field w-full"
                            value={s.protocol}
                            onChange={(e) => patchSim(i, { protocol: e.target.value, series: null })}
                            aria-label={t('common.protocol')}
                          >
                            {(available.length > 0 ? available : protocols).map((p) => (
                              <option key={p.id} value={p.id}>
                                {p.displayName}
                              </option>
                            ))}
                          </select>
                        </td>
                        <td>
                          <select
                            className="field w-full"
                            value={s.series ?? ''}
                            onChange={(e) => patchSim(i, { series: e.target.value === '' ? null : e.target.value })}
                            aria-label={t('common.series')}
                          >
                            <option value="">-</option>
                            {seriesOf(s.protocol).map((name) => (
                              <option key={name} value={name}>
                                {name}
                              </option>
                            ))}
                          </select>
                        </td>
                        <td>
                          <input
                            className="field w-full font-mono"
                            inputMode="numeric"
                            value={s.tcp ?? ''}
                            placeholder="auto"
                            onChange={(e) => patchSim(i, { tcp: toPort(e.target.value) })}
                            aria-label={t('cli.headless.col.tcp')}
                          />
                        </td>
                        <td>
                          <input
                            className="field w-full font-mono"
                            inputMode="numeric"
                            value={s.udp ?? ''}
                            placeholder={supportsUdp(s.protocol) ? '—' : 'n/a'}
                            disabled={!supportsUdp(s.protocol)}
                            onChange={(e) => patchSim(i, { udp: toPort(e.target.value) })}
                            aria-label={t('cli.headless.col.udp')}
                          />
                        </td>
                        <td>
                          <input
                            className="field w-full font-mono"
                            placeholder="examples/scenario-timer.json"
                            value={s.scenario ?? ''}
                            onChange={(e) => patchSim(i, { scenario: e.target.value === '' ? null : e.target.value })}
                            aria-label={t('dash.new.scenario')}
                          />
                        </td>
                        <td>
                          <button
                            className={`btn w-full ${s.dynamics.length > 0 ? 'btn-primary' : 'btn-ghost'}`}
                            onClick={() => setDynRow(dynRow === i ? null : i)}
                            aria-expanded={dynRow === i}
                            title={t('dyn.host.edit')}
                          >
                            {s.dynamics.length > 0 ? t('dyn.host.count', { n: s.dynamics.length }) : t('dyn.add')}
                          </button>
                        </td>
                        <td className="text-right">
                          <button
                            className="btn btn-ghost"
                            onClick={() => removeSim(i)}
                            title={t('common.delete')}
                            aria-label={t('common.delete')}
                          >
                            ✕
                          </button>
                        </td>
                        </tr>
                        {dynRow === i && (
                          <tr>
                            <td colSpan={7} className="p-3">
                              <HostDynamicsEditor
                                protocol={s.protocol}
                                series={s.series}
                                rules={s.dynamics}
                                onChange={(rules) => patchSim(i, { dynamics: rules })}
                              />
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    ))}
                    {model.simulators.length === 0 && (
                      <tr>
                        <td colSpan={7} className="py-6 text-center text-slate-500">
                          {t('cli.headless.simEmpty')}
                        </td>
                      </tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="grid gap-4 md:grid-cols-3">
              <div className="space-y-3">
                <div className="text-sm font-semibold text-slate-200">{t('cli.headless.api')}</div>
                <label className="flex items-center justify-between text-sm">
                  <span className="text-slate-300">{t('cli.headless.api.enabled')}</span>
                  <input
                    type="checkbox"
                    checked={model.api.enabled}
                    onChange={(e) => updateModel({ ...model, api: { ...model.api, enabled: e.target.checked } })}
                    className="accent-cyan-500"
                  />
                </label>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.api.port')}
                  <input
                    className="field mt-1 w-full font-mono"
                    inputMode="numeric"
                    value={model.api.port}
                    onChange={(e) =>
                      updateModel({ ...model, api: { ...model.api, port: Number(e.target.value) || 0 } })
                    }
                  />
                </label>
              </div>

              <div className="space-y-3">
                <div className="text-sm font-semibold text-slate-200">{t('cli.headless.logging')}</div>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.logging.level')}
                  <select
                    className="field mt-1 w-full"
                    value={model.logging.level}
                    onChange={(e) => updateModel({ ...model, logging: { level: e.target.value } })}
                  >
                    {logLevels.map((l) => (
                      <option key={l}>{l}</option>
                    ))}
                  </select>
                </label>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.globalScenario')}
                  <input
                    className="field mt-1 w-full font-mono"
                    placeholder="examples/scenario-timer.json"
                    value={model.scenario ?? ''}
                    onChange={(e) => updateModel({ ...model, scenario: e.target.value === '' ? null : e.target.value })}
                  />
                </label>
              </div>

              <div className="space-y-3">
                <div className="text-sm font-semibold text-slate-200">{t('cli.headless.opcua')}</div>
                <label className="flex items-center justify-between text-sm">
                  <span className="text-slate-300">{t('cli.headless.opcua.enabled')}</span>
                  <input
                    type="checkbox"
                    checked={model.opcua.enabled}
                    onChange={(e) => updateModel({ ...model, opcua: { ...model.opcua, enabled: e.target.checked } })}
                    className="accent-cyan-500"
                  />
                </label>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.opcua.port')}
                  <input
                    className="field mt-1 w-full font-mono"
                    inputMode="numeric"
                    value={model.opcua.port}
                    onChange={(e) =>
                      updateModel({ ...model, opcua: { ...model.opcua, port: Number(e.target.value) || 0 } })
                    }
                  />
                </label>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.opcua.range')}
                  <input
                    className="field mt-1 w-full font-mono"
                    inputMode="numeric"
                    value={model.opcua.range}
                    onChange={(e) =>
                      updateModel({ ...model, opcua: { ...model.opcua, range: Number(e.target.value) || 0 } })
                    }
                  />
                </label>
                <label className="block text-xs text-slate-400">
                  {t('cli.headless.opcua.pkiRoot')}
                  <input
                    className="field mt-1 w-full font-mono"
                    placeholder="/app/pki"
                    value={model.opcua.pkiRoot ?? ''}
                    onChange={(e) =>
                      updateModel({ ...model, opcua: { ...model.opcua, pkiRoot: e.target.value === '' ? null : e.target.value } })
                    }
                  />
                </label>
              </div>
            </div>
          </div>
        ) : (
          <label className="block">
            <span className="mb-1 block text-[11px] uppercase tracking-widest text-slate-500">
              {t('cli.headless.json')}
            </span>
            <textarea
              className="field scroll-thin h-80 w-full font-mono text-[11px] leading-relaxed"
              spellCheck={false}
              value={raw}
              onChange={(e) => onRawChange(e.target.value)}
              aria-label={t('cli.headless.json')}
            />
          </label>
        )}

        <div className="mt-3 space-y-1 text-[11px]" role="status" aria-live="polite">
          {issues.errors.length === 0 ? (
            <p className="text-ok">{t('cli.headless.valid')}</p>
          ) : (
            issues.errors.map((e) => (
              <p key={e} className="text-err">
                ✕ {e}
              </p>
            ))
          )}
          {issues.warnings.map((w) => (
            <p key={w} className="text-warn">
              △ {w}
            </p>
          ))}
        </div>

        <div className="mt-4 flex flex-wrap gap-2">
          <button className="btn btn-ghost" onClick={() => void copy()}>
            {t('cli.headless.copy')}
          </button>
          <button className="btn btn-ghost" onClick={download}>
            {t('cli.headless.download')}
          </button>
          <button className="btn btn-ghost" onClick={fromRunning}>
            {t('cli.headless.fromRunning')}
          </button>
          <button
            className="btn btn-primary"
            onClick={() => void launch()}
            disabled={busy || issues.errors.length > 0}
            title={issues.errors.length > 0 ? t('cli.headless.fixFirst') : undefined}
          >
            {busy && <span className="spinner" aria-hidden="true" />}
            {t('cli.headless.launch')}
          </button>
        </div>
      </Card>

      <Card title={t('cli.headless.schema')}>
        <div className="scroll-thin overflow-x-auto">
          <table className="tbl">
            <thead>
              <tr>
                <th>{t('cli.headless.col.field')}</th>
                <th className="w-24">{t('cli.headless.col.type')}</th>
                <th className="w-20">{t('cli.headless.col.required')}</th>
                <th className="w-32">{t('cli.headless.col.default')}</th>
                <th>{t('common.description')}</th>
              </tr>
            </thead>
            <tbody>
              {schemaRows.map((r) => (
                <tr key={r.field}>
                  <td className="font-mono text-xs text-accent-400">{r.field}</td>
                  <td className="font-mono text-xs text-slate-400">{r.type}</td>
                  <td className="text-xs">
                    <span className={`badge ${r.required ? 'bg-warn/15 text-warn' : 'bg-ink-700 text-slate-400'}`}>
                      {r.required ? t('cli.headless.required.yes') : t('cli.headless.required.no')}
                    </span>
                  </td>
                  <td className="font-mono text-xs text-slate-500">{r.defaultValue}</td>
                  <td className="text-xs text-slate-500">{t(r.desc)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="mt-3 text-[11px] leading-relaxed text-slate-500">{t('cli.headless.schemaHint')}</p>
      </Card>
    </>
  )
}
