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

function byId(list: DynamicValueDto[]): Record<string, DynamicValueDto> {
  const out: Record<string, DynamicValueDto> = {}
  for (const d of list) out[d.id ?? `${d.type}${d.address}`] = d
  return out
}

/**
 * 起動中シミュレータの「値の自動変化」をライブで操作するパネル (#50)。
 * 編集はローカル状態で行い、「反映」でまとめてサーバーへ送る。
 * 有効 / 無効のチェックだけは現場で素早く切り替えたいので即反映する。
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

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const targetId =
    target !== '' && running.some((s) => (s.serverId ?? '') === target) ? target : (running[0]?.serverId ?? '')
  const targetSim = useMemo(() => running.find((s) => (s.serverId ?? '') === targetId), [running, targetId])
  const deviceTypes = useDeviceTypes(targetSim?.protocol, targetSim?.series)

  const dirty = useMemo(() => targetId !== '' && JSON.stringify(rules) !== saved, [rules, saved, targetId])

  /** サーバーの実態を編集値へ揃える。 */
  const resetTo = useCallback((list: DynamicValueDto[]) => {
    const next = list.map(toRule)
    const serialized = JSON.stringify(next)
    savedRef.current = serialized
    dirtyRef.current = false
    setRulesState(next)
    setSaved(serialized)
    setStatuses(byId(list))
  }, [])

  const setRules = useCallback((next: DynamicRuleDto[]) => {
    dirtyRef.current = JSON.stringify(next) !== savedRef.current
    setRulesState(next)
  }, [])

  /** 実行状態を取り込む。未反映の編集がある場合は状態だけ更新し、編集内容へは触らない。 */
  const refresh = useCallback(
    async (silent = false) => {
      if (!targetId || loadingRef.current) return
      loadingRef.current = true
      try {
        const list = await api.listDynamics(targetId)
        if (dirtyRef.current) {
          setStatuses(byId(list))
          return
        }
        const next = list.map(toRule)
        const serialized = JSON.stringify(next)
        savedRef.current = serialized
        dirtyRef.current = false
        setRulesState(next)
        setSaved(serialized)
        setStatuses(byId(list))
      } catch (e) {
        if (!silent) toast.push(t('dyn.toast.loadFailed', { msg: msg(e) }), 'error')
      } finally {
        loadingRef.current = false
      }
    },
    [t, toast, targetId],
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
    if (!targetId) return
    setBusy(true)
    try {
      resetTo(await api.replaceDynamics(targetId, rules))
      toast.push(t('dyn.toast.applied', { n: rules.length }), 'success')
    } catch (e) {
      toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  const clearAll = async () => {
    if (!targetId) return
    setBusy(true)
    try {
      const res = await api.clearDynamics(targetId)
      resetTo([])
      toast.push(t('dyn.toast.cleared', { n: res.cleared }), 'info')
    } catch (e) {
      toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  /** チェックボックスは即反映。まだ未適用のルールは PATCH せずローカル状態だけ変える。 */
  const toggleEnabled = (rule: DynamicRuleDto, index: number, enabled: boolean) => {
    const next = rules.map((r, i) => (i === index ? { ...r, enabled } : r))
    setRulesState(next)

    const id = rule.id && rule.id !== '' ? rule.id : `${rule.type}${rule.address}`
    if (!targetId || statuses[id] === undefined) {
      dirtyRef.current = JSON.stringify(next) !== savedRef.current
      return
    }

    // 有効 / 無効は PATCH で即反映されるため、保存済み基準にも同じ変更を織り込んで「未適用」表示を避ける。
    try {
      const base = JSON.parse(savedRef.current) as DynamicRuleDto[]
      const at = base.findIndex((b) => (b.id && b.id !== '' ? b.id : `${b.type}${b.address}`) === id)
      if (at >= 0) {
        base[at] = { ...base[at], enabled }
        savedRef.current = JSON.stringify(base)
        setSaved(savedRef.current)
      }
    } catch {
      /* 基準が不整合なら次回ポーリングで揃う */
    }
    dirtyRef.current = JSON.stringify(next) !== savedRef.current

    void api
      .setDynamicEnabled(targetId, id, enabled)
      .then((updated) => setStatuses((prev) => ({ ...prev, [id]: updated })))
      .catch((e: unknown) => toast.push(t('dyn.toast.applyFailed', { msg: msg(e) }), 'error'))
  }

  // 対象未選択時は前回の編集内容を見せない。
  const visible = targetId ? rules : []
  const enabledCount = visible.filter((r) => r.enabled).length

  return (
    <Card
      title={t('dyn.title')}
      actions={
        <>
          <label className="text-xs text-slate-400">
            {t('client.simulator')}
            <select className="field ml-2 w-32 sm:w-40" value={targetId} onChange={(e) => setTarget(e.target.value)}>
              {running.length === 0 && <option value="">-</option>}
              {running.map((s) => (
                <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                  {s.serverId} ({s.protocol})
                </option>
              ))}
            </select>
          </label>
          <button className="btn btn-ghost" onClick={() => void refresh()} disabled={!targetId}>
            {t('dyn.reload')}
          </button>
          <button
            className="btn btn-danger"
            onClick={() => void clearAll()}
            disabled={!targetId || busy || visible.length === 0}
          >
            {t('dyn.clearAll')}
          </button>
          <button className="btn btn-primary" onClick={() => void apply()} disabled={!targetId || busy || !dirty}>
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
        {running.length === 0 && <span className="text-warn">{t('client.noSim')}</span>}
      </div>

      <DynamicsEditor
        rules={visible}
        onChange={setRules}
        statuses={statuses}
        defaultType={pickDefaultDeviceType(targetSim?.protocol ?? 'mitsubishi', deviceTypes)}
        deviceTypes={deviceTypes}
        onToggleEnabled={toggleEnabled}
      />
    </Card>
  )
}
