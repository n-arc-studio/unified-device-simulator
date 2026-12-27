import { useMemo, useState } from 'react'
import { Card, Stat, StatusDot } from '../components/ui'
import { ConfirmDialog } from '../components/Modal'
import { DeviceMonitor } from '../components/DeviceMonitor'
import { DynamicsPanel } from '../components/DynamicsPanel'
import { SimulatorFormModal, type SimulatorFormValues } from '../components/SimulatorFormModal'
import { useToast } from '../toast-context'
import { useAppState, type SimulatorRow } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import { formatUptime } from '../format'
import type { StartSimulatorRequest } from '../api/types'

const SNAPSHOT_KEY = 'pls.snapshotPath'

/** 例外を UI 向けメッセージ文字列に潰す。 */
function msg(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/**
 * OPC UA 公開の状態を 1 行で示すストリップ (#47)。
 * OPC UA はシミュレータではなく公開レイヤなので、台数統計とは分けて表示する。
 */
function OpcUaStrip() {
  const { opcua } = useAppState()
  const { t } = useI18n()
  if (!opcua) return null

  const tone = !opcua.enabled
    ? 'text-slate-500'
    : opcua.running
      ? 'text-ok'
      : opcua.error
        ? 'text-err'
        : 'text-warn'
  const label = !opcua.enabled
    ? t('settings.opcua.disabled')
    : opcua.running
      ? t('settings.opcua.running')
      : opcua.error
        ? t('settings.opcua.failed')
        : t('settings.opcua.stopped')

  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-md border border-ink-700 bg-ink-900 px-3 py-2 text-xs">
      <span className="font-medium text-slate-300">OPC UA</span>
      <span className={tone}>{label}</span>
      {opcua.running && (
        <>
          <span className="font-mono text-slate-400">{opcua.endpointUrl}</span>
          <span className="text-slate-500">
            {t('settings.opcua.published')}: <span className="font-mono text-slate-300">{opcua.published.length}</span>
          </span>
        </>
      )}
      {opcua.error && <span className="text-err/90">{opcua.error}</span>}
    </div>
  )
}

export default function Dashboard() {
  const {
    sims,
    protocols,
    stats,
    statsHistory,
    runningCount,
    connectionCount,
    opcua,
    startRow,
    stopRow,
    startAll,
    stopAll,
    addSimulator,
    updateRow,
    removeRow,
  } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const [target, setTarget] = useState('')
  const [showNew, setShowNew] = useState(false)
  const [editTarget, setEditTarget] = useState<SimulatorRow | null>(null)
  const [confirmStopAll, setConfirmStopAll] = useState(false)
  const [scenarioPath, setScenarioPath] = useState('')
  const [snapshotPath, setSnapshotPath] = useState(
    () => localStorage.getItem(SNAPSHOT_KEY) ?? 'out/snapshot-{timestamp}.json',
  )

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const targetId =
    target !== '' && running.some((s) => (s.serverId ?? '') === target) ? target : (running[0]?.serverId ?? '')

  const onToggle = async (row: SimulatorRow) => {
    try {
      if (row.running) {
        await stopRow(row.id)
        toast.push(t('dash.toast.stopped', { name: row.protocol }), 'warn')
      } else {
        await startRow(row.id)
        toast.push(t('dash.toast.started', { name: row.protocol }), 'success')
      }
    } catch (e) {
      toast.push(t(row.running ? 'dash.toast.stopFailed' : 'dash.toast.startFailed', { msg: msg(e) }), 'error')
    }
  }

  const onStartAll = async () => {
    const n = await startAll()
    toast.push(n > 0 ? t('dash.toast.startAll', { n }) : t('dash.toast.startAllNone'), n > 0 ? 'success' : 'info')
  }

  const onStopAll = async () => {
    const n = await stopAll()
    setConfirmStopAll(false)
    toast.push(t('dash.toast.stopAll', { n }), 'warn')
  }

  const onRemove = async (row: SimulatorRow) => {
    try {
      await removeRow(row.id)
      toast.push(t('dash.toast.rowRemoved', { name: row.serverId ?? row.id }), 'info')
    } catch (e) {
      toast.push(t('dash.toast.stopFailed', { msg: msg(e) }), 'error')
    }
  }

  const onSaveEdit = async (row: SimulatorRow, req: StartSimulatorRequest) => {
    try {
      await updateRow(row.id, req)
      setEditTarget(null)
      toast.push(t('dash.toast.rowUpdated', { name: row.serverId ?? row.id }), 'success')
    } catch (e) {
      toast.push(t('dash.toast.updateFailed', { msg: msg(e) }), 'error')
    }
  }

  const formInitial = (row: SimulatorRow): SimulatorFormValues => ({
    protocol: row.protocol,
    series: row.series,
    tcp: row.tcp,
    udp: row.udp,
    scenario: row.scenario,
  })

  const onSnapshot = async () => {
    if (!targetId) {
      toast.push(t('client.noSim'), 'error')
      return
    }
    try {
      localStorage.setItem(SNAPSHOT_KEY, snapshotPath)
      const res = await api.snapshot(targetId, snapshotPath)
      toast.push(t('dash.toast.snapshotOk', { path: res.path }), 'success')
    } catch (e) {
      toast.push(t('dash.toast.snapshotFailed', { msg: msg(e) }), 'error')
    }
  }

  const onApplyScenario = async () => {
    if (!targetId || scenarioPath.trim() === '') return
    try {
      await api.applyScenario(targetId, scenarioPath.trim())
      toast.push(t('dash.toast.scenarioApplied'), 'success')
    } catch (e) {
      toast.push(t('dash.toast.scenarioFailed', { msg: msg(e) }), 'error')
    }
  }

  const peak = Math.max(1, ...statsHistory)

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Stat
          label={t('dash.stat.system')}
          value={stats.systemOnline ? t('dash.stat.online') : t('dash.stat.idle')}
          tone={stats.systemOnline ? 'ok' : 'warn'}
          sub={stats.systemOnline ? t('dash.stat.systemOk') : t('dash.stat.systemIdle')}
        />
        <Stat label={t('dash.stat.active')} value={`${runningCount} / ${sims.length}`} sub={t('dash.stat.activeSub')} />
        <Stat
          label={t('dash.stat.connections')}
          value={connectionCount}
          tone="accent"
          sub={t('dash.stat.connectionsSub')}
        />
        <Stat
          label={t('dash.stat.throughput')}
          value={stats.throughputPerSec.toFixed(1)}
          sub={t('dash.stat.throughputSub', { n: stats.readOperations + stats.writeOperations })}
        />
      </div>

      {opcua && <OpcUaStrip />}

      <Card
        title={t('dash.running')}
        actions={
          <>
            <button className="btn btn-ghost" onClick={() => setShowNew(true)}>
              {t('dash.btn.new')}
            </button>
            <button className="btn btn-primary" onClick={() => void onStartAll()}>
              {t('dash.btn.startAll')}
            </button>
            <button className="btn btn-danger" onClick={() => setConfirmStopAll(true)} disabled={runningCount === 0}>
              {t('dash.btn.stopAll')}
            </button>
          </>
        }
      >
        <div className="scroll-thin overflow-x-auto">
          <table className="tbl">
            <thead>
              <tr>
                <th scope="col">{t('dash.col.name')}</th>
                <th scope="col">{t('dash.col.protocol')}</th>
                <th scope="col">{t('dash.col.endpoint')}</th>
                <th scope="col">{t('dash.col.conn')}</th>
                <th scope="col">{t('dash.col.ops')}</th>
                <th scope="col">{t('dash.col.uptime')}</th>
                <th scope="col">{t('dash.col.status')}</th>
                <th scope="col" className="text-right">
                  {t('common.actions')}
                </th>
              </tr>
            </thead>
            <tbody>
              {sims.map((s) => (
                <tr key={s.id}>
                  <td className="font-medium text-slate-200">
                    {s.serverId ?? s.id}
                    {s.orphan && <span className="badge ml-2 bg-warn/15 text-warn">{t('dash.orphan')}</span>}
                  </td>
                  <td>
                    <span className="badge bg-accent-600/20 text-accent-400">
                      {protocols.find((p) => p.id === s.protocol)?.displayName ?? s.protocol}
                    </span>
                  </td>
                  <td className="font-mono text-xs">
                    127.0.0.1:{s.tcp ?? '-'}
                    {s.udp !== null && <span className="text-slate-500"> · UDP {s.udp}</span>}
                  </td>
                  <td className="font-mono">{s.connections}</td>
                  <td className="font-mono text-xs">
                    {s.readOperations} / {s.writeOperations}
                  </td>
                  <td className="font-mono text-xs">{s.running ? formatUptime(s.uptimeSec) : '-'}</td>
                  <td>
                    <StatusDot on={s.running} />
                  </td>
                  <td className="whitespace-nowrap text-right">
                    <button className={`btn ${s.running ? 'btn-danger' : 'btn-primary'}`} onClick={() => void onToggle(s)}>
                      {s.running ? t('common.stop') : t('common.start')}
                    </button>
                    {!s.orphan && (
                      <button
                        className="btn btn-ghost ml-1"
                        onClick={() => setEditTarget(s)}
                        title={t('dash.btn.edit')}
                        aria-label={t('dash.btn.edit')}
                      >
                        ✎
                      </button>
                    )}
                    <button
                      className="btn btn-ghost ml-1"
                      onClick={() => void onRemove(s)}
                      title={t('common.delete')}
                      aria-label={t('common.delete')}
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              ))}
              {sims.length === 0 && (
                <tr>
                  <td colSpan={8} className="py-10 text-center text-slate-500">
                    {t('dash.empty')}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      </Card>

      <DeviceMonitor />

      <DynamicsPanel />

      <div className="grid gap-4 xl:grid-cols-3">
        <Card title={t('dash.data')}>
          <label className="block text-xs text-slate-400">
            {t('client.simulator')}
            <select className="field mt-1 w-full" value={targetId} onChange={(e) => setTarget(e.target.value)}>
              {running.length === 0 && <option value="">-</option>}
              {running.map((s) => (
                <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                  {s.serverId} ({s.protocol})
                </option>
              ))}
            </select>
          </label>

          <label className="mt-3 block text-xs text-slate-400">
            {t('dash.new.scenario')}
            <input
              className="field mt-1 w-full font-mono"
              placeholder="examples/scenario-timer.json"
              value={scenarioPath}
              onChange={(e) => setScenarioPath(e.target.value)}
            />
          </label>
          <button
            className="btn btn-primary mt-2 w-full justify-center"
            onClick={() => void onApplyScenario()}
            disabled={!targetId || scenarioPath.trim() === ''}
          >
            {t('common.load')}
          </button>

          <label className="mt-4 block text-xs text-slate-400">
            {t('dash.snapshot.aria')}
            <input
              className="field mt-1 w-full font-mono"
              value={snapshotPath}
              placeholder={t('dash.snapshot.ph')}
              onChange={(e) => setSnapshotPath(e.target.value)}
            />
          </label>
          <button
            className="btn btn-ghost mt-2 w-full justify-center"
            onClick={() => void onSnapshot()}
            disabled={!targetId}
          >
            {t('dash.snapshot.btn')}
          </button>
          {running.length === 0 && <p className="mt-3 text-[11px] text-warn">{t('client.noSim')}</p>}
        </Card>

        <Card title={t('dash.throughput')} className="xl:col-span-2">
          {statsHistory.length === 0 ? (
            <p className="py-6 text-center text-sm text-slate-500">{t('common.loading')}</p>
          ) : (
            <div className="flex items-end gap-1" role="img" aria-label={t('dash.throughput')}>
              {statsHistory.map((v, i) => (
                <div
                  key={i}
                  className="flex-1 rounded-sm bg-accent-600/60 transition hover:bg-accent-500"
                  style={{ height: Math.max(2, (v / peak) * 72) }}
                  title={`${v.toFixed(1)} ops/s`}
                />
              ))}
            </div>
          )}
        </Card>
      </div>

      {showNew && (
        <SimulatorFormModal
          protocols={protocols}
          title={t('dash.new.title')}
          submitLabel={t('dash.new.launch')}
          onClose={() => setShowNew(false)}
          onSubmit={(req) => {
            void addSimulator(req)
              .then((row) =>
                toast.push(
                  t('dash.toast.simStarted', { name: row.protocol, endpoint: `127.0.0.1:${row.tcp ?? '-'}` }),
                  'success',
                ),
              )
              .catch((e: unknown) => toast.push(t('dash.toast.startFailed', { msg: msg(e) }), 'error'))
            setShowNew(false)
          }}
        />
      )}

      {editTarget && (
        <SimulatorFormModal
          protocols={protocols}
          title={t('dash.edit.title')}
          submitLabel={t('dash.edit.save')}
          initial={formInitial(editTarget)}
          onClose={() => setEditTarget(null)}
          onSubmit={(req) => void onSaveEdit(editTarget, req)}
        />
      )}

      {confirmStopAll && (
        <ConfirmDialog
          title={t('dash.confirm.stopAllTitle')}
          message={t('dash.confirm.stopAllMsg')}
          confirmLabel={t('dash.btn.stopAll')}
          danger
          onCancel={() => setConfirmStopAll(false)}
          onConfirm={() => void onStopAll()}
        />
      )}
    </div>
  )
}
