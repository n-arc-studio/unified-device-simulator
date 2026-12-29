import { useState } from 'react'
import { useI18n } from '../i18n/locale-context'
import {
  dynamicByteOrders,
  dynamicFormats,
  dynamicModes,
  naturalWordCount,
  type DeviceInfoDto,
  type DynamicByteOrder,
  type DynamicFormat,
  type DynamicMode,
  type DynamicRuleDto,
  type DynamicValueDto,
} from '../api/types'
import { byteOrderLabelKeys } from '../format'
import type { TKey } from '../i18n/dict'
import { applyFormatDefaults, newDynamicRule, resolveDynamicFormat } from './dynamics-model'

const modeKeys: Record<DynamicMode, TKey> = {
  increment: 'dyn.mode.increment',
  decrement: 'dyn.mode.decrement',
  random: 'dyn.mode.random',
  sine: 'dyn.mode.sine',
  toggle: 'dyn.mode.toggle',
  sequence: 'dyn.mode.sequence',
}

/** そのモードで意味を持つ追加フィールド。 */
function fieldsFor(mode: DynamicMode): ('step' | 'period' | 'values')[] {
  switch (mode) {
    case 'increment':
    case 'decrement':
      return ['step']
    case 'sine':
      return ['period']
    case 'toggle':
    case 'sequence':
      return ['values']
    default:
      return []
  }
}

function num(raw: string): number {
  const n = Number(raw)
  return Number.isFinite(n) ? n : 0
}

function ruleKey(rule: DynamicRuleDto, index: number): string {
  return rule.id && rule.id !== '' ? rule.id : `${rule.type}${rule.address}#${index}`
}

/** 数値入力。ラベル付きで狭い幅に並ぶ。 */
function Num({
  label,
  value,
  onValue,
  step,
  ariaLabel,
}: {
  label: string
  value: number
  onValue: (v: number) => void
  step?: number
  ariaLabel?: string
}) {
  return (
    <label className="block text-[11px] text-slate-400">
      {label}
      <input
        className="field mt-1 w-full font-mono"
        inputMode="decimal"
        step={step}
        value={value}
        onChange={(e) => onValue(num(e.target.value))}
        aria-label={ariaLabel ?? label}
      />
    </label>
  )
}

/**
 * 値列（sequence / toggle）の入力。カンマ区切りをそのまま打てるよう、
 * フォーカスを離れるまでローカル文字列を保持する。
 */
function ValuesField({ values, onValues }: { values: number[]; onValues: (v: number[]) => void }) {
  const { t } = useI18n()
  const [raw, setRaw] = useState(values.join(', '))

  const commit = () => {
    const parsed = raw
      .split(',')
      .map((s) => Number(s.trim()))
      .filter((n) => Number.isFinite(n))
    onValues(parsed)
    setRaw(parsed.join(', '))
  }

  return (
    <label className="block text-[11px] text-slate-400 sm:col-span-2">
      {t('dyn.values')}
      <input
        className="field mt-1 w-full font-mono"
        value={raw}
        placeholder="0, 100, 250"
        onChange={(e) => setRaw(e.target.value)}
        onBlur={commit}
        onKeyDown={(e) => {
          if (e.key === 'Enter') commit()
        }}
        aria-label={t('dyn.values')}
      />
    </label>
  )
}

/**
 * 値の自動変化ルールの編集一覧 (#50)。
 * 宣言的にルール配列を操作するだけなので、ダッシュボード（サーバーへ即時反映）と
 * ヘッドレス設定エディタ（simulator.json のモデルへ書き戻す）の両方で使い回せる。
 * 1 ルール = 1 カードにし、狭い画面では 1 列へ折り返す。
 */
export function DynamicsEditor({
  rules,
  onChange,
  statuses,
  defaultType = 'D',
  deviceTypes,
  onToggleEnabled,
}: {
  rules: DynamicRuleDto[]
  onChange: (next: DynamicRuleDto[]) => void
  /** 実行状態。指定するとカード下に直近値と適用回数を出す。 */
  statuses?: Record<string, DynamicValueDto>
  /** 「ルールを追加」で作るルールの初期デバイスタイプ */
  defaultType?: string
  /** 対象プロトコルの実在種別。指定すると種別は選択式になり、省略・取得失敗時のみ自由入力になる。 */
  deviceTypes?: DeviceInfoDto[] | null
  /** 指定すると有効/無効の切替を onChange ではなくこちらへ投げる（ライブ操作中に即時反映するため）。 */
  onToggleEnabled?: (rule: DynamicRuleDto, index: number, enabled: boolean) => void
}) {
  const { t } = useI18n()

  const patch = (index: number, p: Partial<DynamicRuleDto>) =>
    onChange(rules.map((r, i) => (i === index ? { ...r, ...p } : r)))

  const remove = (index: number) => onChange(rules.filter((_, i) => i !== index))

  const add = () => onChange([...rules, newDynamicRule(defaultType, rules.length === 0 ? 100 : rules[rules.length - 1].address + 1)])

  return (
    <div className="space-y-3">
      {rules.length === 0 ? (
        <p className="rounded-md border border-dashed border-ink-600 px-3 py-6 text-center text-xs text-slate-500">
          {t('dyn.empty')}
        </p>
      ) : (
        <div className="grid gap-3 md:grid-cols-2 2xl:grid-cols-3">
          {rules.map((r, i) => {
            const status = statuses?.[r.id && r.id !== '' ? r.id : `${r.type}${r.address}`]
            const fields = fieldsFor(r.mode)
            const resolved = resolveDynamicFormat(r)
            const is32Bit = naturalWordCount(resolved) > 1
            const catalog = deviceTypes && deviceTypes.length > 0 ? deviceTypes : null
            const typeKnown = catalog === null || catalog.some((d) => d.type.toUpperCase() === r.type.toUpperCase())
            return (
              <section
                key={ruleKey(r, i)}
                className={`rounded-md border p-3 ${r.enabled ? 'border-ink-600 bg-ink-900' : 'border-ink-700 bg-ink-950/60 opacity-70'}`}
              >
                <div className="flex flex-wrap items-center gap-2">
                  {catalog ? (
                    <select
                      className={`field min-w-0 flex-1 font-mono font-semibold ${typeKnown ? 'text-accent-400' : 'border-warn/60 text-warn'}`}
                      value={r.type}
                      onChange={(e) => patch(i, { type: e.target.value.toUpperCase() })}
                      aria-label={t('dyn.col.type')}
                      title={typeKnown ? undefined : t('dyn.type.unknown')}
                    >
                      {!typeKnown && <option value={r.type}>{`${r.type} — ${t('dyn.type.unknown')}`}</option>}
                      {catalog.map((d) => (
                        <option key={d.type} value={d.type}>
                          {`${d.type} — ${d.name}`}
                        </option>
                      ))}
                    </select>
                  ) : (
                    <input
                      className="field w-16 font-mono font-semibold text-accent-400"
                      value={r.type}
                      onChange={(e) => patch(i, { type: e.target.value.toUpperCase() })}
                      aria-label={t('dyn.col.type')}
                    />
                  )}
                  <input
                    className="field w-20 font-mono"
                    inputMode="numeric"
                    value={r.address}
                    onChange={(e) => patch(i, { address: Math.max(0, Math.trunc(num(e.target.value))) })}
                    aria-label={t('dyn.col.address')}
                  />
                  <select
                    className="field min-w-0 flex-1"
                    value={r.mode}
                    onChange={(e) => patch(i, { mode: e.target.value as DynamicMode })}
                    aria-label={t('dyn.col.mode')}
                  >
                    {dynamicModes.map((m) => (
                      <option key={m} value={m}>
                        {t(modeKeys[m])}
                      </option>
                    ))}
                  </select>
                  <label className="flex items-center gap-1.5 text-[11px] text-slate-400" title={t('dyn.enabled')}>
                    <input
                      type="checkbox"
                      checked={r.enabled}
                      onChange={(e) =>
                        onToggleEnabled ? onToggleEnabled(r, i, e.target.checked) : patch(i, { enabled: e.target.checked })
                      }
                      className="accent-cyan-500"
                      aria-label={t('dyn.enabled')}
                    />
                    {t('dyn.enabled')}
                  </label>
                  <button
                    className="btn btn-ghost"
                    onClick={() => remove(i)}
                    title={t('dyn.removeRule')}
                    aria-label={t('dyn.removeRule')}
                  >
                    ✕
                  </button>
                </div>

                {!typeKnown && <p className="mt-2 text-[11px] text-warn">{t('dyn.type.unknown')}</p>}

                <div className="mt-3 grid grid-cols-2 gap-2 sm:grid-cols-3">
                  <Num label={t('dyn.interval')} value={r.intervalMs} onValue={(v) => patch(i, { intervalMs: Math.max(1, Math.trunc(v)) })} />
                  <Num label={t('dyn.min')} value={r.min} onValue={(v) => patch(i, { min: v })} />
                  <Num label={t('dyn.max')} value={r.max} onValue={(v) => patch(i, { max: v })} />
                  {fields.includes('step') && <Num label={t('dyn.step')} value={r.step} onValue={(v) => patch(i, { step: v })} />}
                  {fields.includes('period') && (
                    <Num label={t('dyn.period')} value={r.periodMs} onValue={(v) => patch(i, { periodMs: Math.max(1, Math.trunc(v)) })} />
                  )}
                  <label className="block text-[11px] text-slate-400">
                    {t('dyn.format')}
                    <select
                      className="field mt-1 w-full"
                      value={r.format ?? ''}
                      onChange={(e) => patch(i, applyFormatDefaults(r, e.target.value === '' ? null : (e.target.value as DynamicFormat)))}
                      aria-label={t('dyn.format')}
                    >
                      <option value="">{t('dyn.format.auto')}</option>
                      {dynamicFormats.map((f) => (
                        <option key={f} value={f}>
                          {f}
                        </option>
                      ))}
                    </select>
                    {!r.format && (
                      <span className="mt-1 block text-[10px] text-slate-500">
                        {t('dyn.format.resolved', { format: resolved, size: naturalWordCount(resolved) })}
                      </span>
                    )}
                  </label>
                  {is32Bit && (
                    <label className="block text-[11px] text-slate-400" title={t('dyn.byteOrder.hint')}>
                      {t('dyn.byteOrder')}
                      <select
                        className="field mt-1 w-full"
                        value={r.byteOrder ?? 'little'}
                        onChange={(e) => patch(i, { byteOrder: e.target.value as DynamicByteOrder })}
                        aria-label={t('dyn.byteOrder')}
                      >
                        {dynamicByteOrders.map((o) => (
                          <option key={o} value={o}>
                            {t(byteOrderLabelKeys[o])}
                          </option>
                        ))}
                      </select>
                    </label>
                  )}
                  {fields.includes('values') && <ValuesField values={r.values} onValues={(v) => patch(i, { values: v })} />}
                  <label className="flex items-center gap-1.5 pt-4 text-[11px] text-slate-400">
                    <input
                      type="checkbox"
                      checked={r.wrap}
                      onChange={(e) => patch(i, { wrap: e.target.checked })}
                      className="accent-cyan-500"
                      aria-label={t('dyn.wrap')}
                    />
                    {t('dyn.wrap')}
                  </label>
                </div>

                {status && (
                  <div className="mt-3 flex flex-wrap items-center gap-x-3 gap-y-1 border-t border-line pt-2 text-[11px]">
                    <span className="text-slate-500">
                      {t('dyn.lastValue')}:{' '}
                      <span className="font-mono text-slate-200">{status.lastValue ?? '—'}</span>
                    </span>
                    <span className="text-slate-500">
                      {t('dyn.appliedCount')}:{' '}
                      <span className="font-mono text-slate-200">{status.appliedCount}</span>
                    </span>
                    <span className={`badge ${status.enabled ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-400'}`}>
                      {status.enabled ? t('dyn.state.running') : t('dyn.state.stopped')}
                    </span>
                  </div>
                )}
              </section>
            )
          })}
        </div>
      )}

      <button className="btn btn-ghost" onClick={add}>
        {t('dyn.add')}
      </button>
    </div>
  )
}
