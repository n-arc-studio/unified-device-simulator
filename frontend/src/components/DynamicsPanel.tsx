import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card } from './ui'
import { DynamicsEditor } from './DynamicsEditor'
import { pickDefaultDeviceType, toRule } from './dynamics-model'
import { useToast } from '../toast-context'
import { useAppState } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { useDeviceTypes } from '../use-device-types'
import { api } from '../api/client'
import type { DynamicRuleDto, DynamicValueDto } from '../api/types'

/** 実行状態の取り込み間隔。値の変化を体感できる程度に頻度が高い。 */
const POLL_MS = 2000

function msg(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/** サーバーがルールを識別するキー（未指定 ID は `種別+アドレス` に落ちる）。 */
function ruleKey(rule: DynamicRuleDto): string {
  return rule.id && rule.id !== '' ? rule.id : `${rule.type}${rule.address}`
}

function byId(list: DynamicValueDto[]): Record<string, DynamicValueDto> {
  const out: Record<string, DynamicValueDto> = {}
  for (const d of list) out[d.id ?? `${d.type}${d.address}`] = d
  return out
}

/**
 * ダッシュボードの行（シミュレータ構成）に紐づく「値の自動変化」を操作するパネル (#50, #76)。
 *
 * 対象は構成 ID なので、シミュレータが停止していても一覧・編集ができる。
 * ルールの出所は構成に保存した永続ルールで、起動中のときだけ実行状態（現在値・次実行時刻）を
 * `/api/dynamics` からマージして見せる。
 * 起動中に適用すると実行中エンジンへそのまま乗り、サーバー側が同じ内容を永続ルールへ書き戻す。
 */
export function DynamicsPanel() {
  const { sims } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const [target, setTarget] = useState('')
  const [rules, setRulesState] = useState<DynamicRuleDto[]>([])
  const [saved, setSaved] = useState('[]')
  const [statuses, setStatuses] = useState<Record<string, DynamicValueDto>>({})
  const [busy, setBusy] = useState(false)

  // ポーリング側から「未反映の編集があるか」を参照するための写し。
  const savedRef = useRef(saved)
  const dirtyRef = useRef(false)
  const loadingRef = useRef(false)

  const targetId = sims.some((s) => s.id === target) ? target : (sims[0]?.id ?? '')
  const row = useMemo(() => sims.find((s) => s.id === targetId), [sims, targetId])
  const deviceTypes = useDeviceTypes(row?.protocol, row?.series)

  const dirty = useMemo(() => targetId !== '' && JSON.stringify(rules) !== saved, [rules, saved, targetId])

  /** 編集値と実行状態をサーバーの実態へ揃える。 */
  const resetTo = useCallback((next: DynamicRuleDto[], nextStatuses: Record<string, DynamicValueDto>) => {
    const serialized = JSON.stringify(next)
    savedRef.current = serialized
    dirtyRef.current = false
    setRulesState(next)
    setSaved(serialized)
    setStatuses(nextStatuses)
  }, [])

  const setRules = useCallback((next: DynamicRuleDto[]) => {
    dirtyRef.current = JSON.stringify(next) !== savedRef.current
    setRulesState(next)
  }, [])

  /**
   * 永続ルールと実行状態を取り込む。未反映の編集がある場合は状態だけ更新し、編集内容へは触らない。
   */
  const refresh = useCallback(
    async (silent = false) => {
      if (!row || loadingRef.current) return
      loadingRef.current = true
      try {
        if (row.orphan) {
          // 構成に紐づかないインスタンス（他端末や CLI が起動したもの）は永続ルールを持たない。
          if (!row.serverId) return
          const list = await api.listDynamics(row.serverId)
          if (dirtyRef.current) {
            setStatuses(byId(list))
            return
          }
          resetTo(list.map(toRule), byId(list))
          return
        }

        const persisted = await api.getProfileDynamics(row.id)
        const live = row.running && row.serverId ? await api.listDynamics(row.serverId) : []
        if (dirtyRef.current) {
          setStatuses(byId(live))
          return
        }
        resetTo(persisted, byId(live))
      } catch (e) {
        if (!silent) toast.push(t('dyn.toast.loadFailed', { msg: msg(e) }), 'error')
      } finally {
        loadingRef.current = false
      }
    },
    [row, t, toast, resetTo],
  )

  useEffect(() => {
    if (!targetId) return
    // refresh は async。setState は fetch 完了後に行うので同期レンダリングは発生しない。
    // oxlint-disable-next-line react/set-state-in-effect
    void refresh(true)
    const id = setInterval(() => void refresh(true), POLL_MS)
    return () => clearInterval(id)
  }, [refresh, targetId])

  const apply = async () => {
    if (!row) return
    setBusy(true)
    try {
      if (row.running && row.serverId) {
        // 起動中はその場で効かせ、サーバー側が同じ内容を永続ルールへ書き戻す (#76)。
        const applied = await api.replaceDynamics(row.serverId, rules)
        resetTo(applied.map(toRule), byId(applied))
      } else if (row.orphan) {
        toast.push(t('dyn.toast.noPersist'), 'warn')
        return
      } else {
        resetTo(await api.replaceProfileDynamics(row.id, rules), {})
      }
      toast.push(t('dyn.toast.applied', { n: rules.length }), 'success')
    } catch (e) {
      toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  const clearAll = async () => {
    if (!row) return
    setBusy(true)
    try {
      if (row.running && row.serverId) {
        const res = await api.clearDynamics(row.serverId)
        resetTo([], {})
        toast.push(t('dyn.toast.cleared', { n: res.cleared }), 'info')
      } else if (row.orphan) {
        toast.push(t('dyn.toast.noPersist'), 'warn')
      } else {
        const cleared = rules.length
        resetTo(await api.replaceProfileDynamics(row.id, []), {})
        toast.push(t('dyn.toast.cleared', { n: cleared }), 'info')
      }
    } catch (e) {
      toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  /**
   * チェックボックスは即反映。
   * 起動中なら実行中エンジン（＝永続ルールにも書き戻される）、停止中なら永続ルールそのものを PATCH する。
   * まだ保存していないルールはサーバーに PATCH せずローカル状態だけ変える。
   */
  const toggleEnabled = (rule: DynamicRuleDto, index: number, enabled: boolean) => {
    const id = ruleKey(rule)
    const next = rules.map((r, i) => (i === index ? { ...r, enabled } : r))
    setRulesState(next)

    // 保存済み基準にも同じ変更を織り込んで「未適用」表示を避ける。
    let persisted = false
    try {
      const base = JSON.parse(savedRef.current) as DynamicRuleDto[]
      const at = base.findIndex((b) => ruleKey(b) === id)
      if (at >= 0) {
        base[at] = { ...base[at], enabled }
        savedRef.current = JSON.stringify(base)
        setSaved(savedRef.current)
        persisted = true
      }
    } catch {
      /* 基準が不整合なら次回ポーリングで揃う */
    }
    dirtyRef.current = JSON.stringify(next) !== savedRef.current

    if (!persisted || !row) return

    const call =
      row.running && row.serverId
        ? api
            .setDynamicEnabled(row.serverId, id, enabled)
            .then((updated) => setStatuses((prev) => ({ ...prev, [id]: updated })))
        : row.orphan
          ? Promise.resolve()
          : api.setProfileDynamicEnabled(row.id, id, enabled)
    void call.catch((e: unknown) => toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error'))
  }

  // 対象未選択時は前回の編集内容を見せない。
  const visible = row ? rules : []
  const enabledCount = visible.filter((r) => r.enabled).length

  return (
    <Card
      title={t('dyn.title')}
      actions={
        <>
          <label className="text-xs text-slate-400">
            {t('client.simulator')}
            <select className="field ml-2 w-32 sm:w-40" value={targetId} onChange={(e) => setTarget(e.target.value)}>
              {sims.length === 0 && <option value="">-</option>}
              {sims.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.id} ({s.protocol}
                  {s.running ? '' : `, ${t('dyn.stopped')}`})
                </option>
              ))}
            </select>
          </label>
          <button className="btn btn-ghost" onClick={() => void refresh()} disabled={!row}>
            {t('dyn.reload')}
          </button>
          <button className="btn btn-danger" onClick={() => void clearAll()} disabled={!row || busy || visible.length === 0}>
            {t('dyn.clearAll')}
          </button>
          <button className="btn btn-primary" onClick={() => void apply()} disabled={!row || busy || !dirty}>
            {busy && <span className="spinner" aria-hidden="true" />}
            {t('dyn.apply')}
          </button>
        </>
      }
    >
      <p className="mb-3 text-xs text-slate-500">{t('dyn.desc')}</p>

      <div className="mb-3 flex flex-wrap items-center gap-2 text-[11px]" role="status" aria-live="polite">
        <span className="badge bg-ink-700 text-slate-300">
          {t('dyn.summary', { total: visible.length, enabled: enabledCount })}
        </span>
        {dirty ? (
          <span className="badge bg-warn/15 text-warn">{t('dyn.dirty')}</span>
        ) : (
          <span className="badge bg-ok/15 text-ok">{t('dyn.synced')}</span>
        )}
        {sims.length === 0 && <span className="text-warn">{t('dyn.noRows')}</span>}
        {row && !row.running && !row.orphan && <span className="text-slate-400">{t('dyn.stoppedHint')}</span>}
      </div>

      <DynamicsEditor
        rules={visible}
        onChange={setRules}
        statuses={statuses}
        defaultType={pickDefaultDeviceType(row?.protocol ?? 'mitsubishi', deviceTypes)}
        deviceTypes={deviceTypes}
        onToggleEnabled={toggleEnabled}
      />
    </Card>
  )
}
