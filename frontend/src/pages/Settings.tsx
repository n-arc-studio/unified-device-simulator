import { useState } from 'react'
import { Card } from '../components/ui'
import { useToast } from '../toast-context'
import { useI18n, locales } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import type { UiSettingsDto } from '../api/types'

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/** 言語切り替えと、設定読み込み完了後に設定フォームを描画する。 */
export default function Settings() {
  const { settings } = useAppState()
  const { t, locale, setLocale } = useI18n()

  return (
    <div className="space-y-4">
      <Card title={t('settings.appearance')}>
        <p className="mb-3 text-xs text-slate-500">{t('settings.languageHint')}</p>
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-sm text-slate-300">{t('common.language')}</span>
          <div className="flex gap-1" role="group" aria-label={t('common.language')}>
            {locales.map((l) => (
              <button
                key={l.id}
                onClick={() => setLocale(l.id)}
                aria-pressed={l.id === locale}
                className={`btn ${l.id === locale ? 'btn-primary' : 'btn-ghost'}`}
              >
                {l.name}
              </button>
            ))}
          </div>
        </div>
      </Card>

      {settings ? <SettingsForm settings={settings} /> : <Card>{t('common.loading')}</Card>}
    </div>
  )
}

/**
 * OPC UA 公開の設定カード (#47)。
 * 設定は UiSettings の一部として「設定を保存」から適用されるが、
 * 実際に公開されているエンドポイントと公開対象はサーバーからの読み取り値を表示する。
 */
function OpcUaCard({ form, patch }: { form: UiSettingsDto; patch: (p: Partial<UiSettingsDto>) => void }) {
  const { opcua } = useAppState()
  const { t } = useI18n()
  const ua = form.opcua ?? { enabled: false, port: 4840, range: 100, pkiRoot: null }

  const badge = !ua.enabled
    ? { cls: 'bg-ink-700 text-slate-500', label: t('settings.opcua.disabled') }
    : opcua?.running
      ? { cls: 'bg-ok/15 text-ok', label: t('settings.opcua.running') }
      : opcua?.error
        ? { cls: 'bg-err/15 text-err', label: t('settings.opcua.failed') }
        : { cls: 'bg-warn/15 text-warn', label: t('settings.opcua.stopped') }

  return (
    <Card title={t('settings.opcua')}>
      <p className="mb-3 text-xs text-slate-500">{t('settings.opcuaDesc')}</p>
      <div className="grid gap-4 lg:grid-cols-2">
        <div className="space-y-3 text-sm">
          <label className="flex items-center justify-between">
            <span className="text-slate-300">{t('settings.opcua.enabled')}</span>
            <input
              type="checkbox"
              checked={ua.enabled}
              onChange={(e) => patch({ opcua: { ...ua, enabled: e.target.checked } })}
              className="accent-cyan-500"
            />
          </label>
          <label className="flex items-center justify-between">
            <span className="text-slate-300">{t('settings.opcua.port')}</span>
            <input
              className="field w-24 font-mono"
              value={ua.port}
              onChange={(e) => patch({ opcua: { ...ua, port: Number(e.target.value) || 0 } })}
            />
          </label>
          <label className="flex items-center justify-between">
            <span className="text-slate-300">{t('settings.opcua.range')}</span>
            <input
              className="field w-24 font-mono"
              value={ua.range}
              onChange={(e) => patch({ opcua: { ...ua, range: Number(e.target.value) || 0 } })}
            />
          </label>
          <p className="text-[11px] leading-relaxed text-slate-500">{t('settings.opcua.hint')}</p>
        </div>

        <div className="space-y-3 text-sm">
          <div className="flex items-center gap-2">
            <span className={`badge ${badge.cls}`}>{badge.label}</span>
            <span className="font-mono text-xs text-slate-400">{opcua?.endpointUrl || '—'}</span>
          </div>
          <label className="block text-xs text-slate-400">
            {t('settings.opcua.endpoint')}
            <input className="field mt-1 w-full font-mono text-slate-400" value={opcua?.endpointUrl ?? ''} readOnly />
          </label>
          <div className="text-xs text-slate-400">
            <div className="mb-1">
              {t('settings.opcua.published')}
              <span className="ml-1 font-mono text-slate-500">({opcua?.published.length ?? 0})</span>
            </div>
            {opcua && opcua.published.length > 0 ? (
              <div className="flex flex-wrap gap-1">
                {opcua.published.map((name) => (
                  <span key={name} className="badge bg-ink-700 font-mono text-slate-300">
                    {name}
                  </span>
                ))}
              </div>
            ) : (
              <span className="text-slate-500">{t('settings.opcua.none')}</span>
            )}
          </div>
          {opcua?.error && <p className="text-[11px] text-err">{opcua.error}</p>}
        </div>
      </div>
    </Card>
  )
}
/** サーバー設定を実際に編集するフォーム。読み込み完了後にのみマウントされる。 */
function SettingsForm({ settings }: { settings: UiSettingsDto }) {
  const { protocols, saveSettings, resetSettings } = useAppState()
  const toast = useToast()
  const { t } = useI18n()
  const [form, setForm] = useState<UiSettingsDto>(settings)
  const [busy, setBusy] = useState(false)

  const patch = (p: Partial<UiSettingsDto>) => setForm((prev) => ({ ...prev, ...p }))

  const toggleProtocol = (id: string) =>
    setForm((prev) => ({
      ...prev,
      enabledProtocols: prev.enabledProtocols.includes(id)
        ? prev.enabledProtocols.filter((x) => x !== id)
        : [...prev.enabledProtocols, id],
    }))

  const onSave = async () => {
    setBusy(true)
    try {
      await saveSettings(form)
      toast.push(t('settings.toast.saved'), 'success')
    } catch (e) {
      toast.push(t('settings.toast.saveFailed', { msg: message(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  const onReset = async () => {
    setBusy(true)
    try {
      const next = await resetSettings()
      setForm(next)
      toast.push(t('settings.toast.reset'), 'info')
    } catch (e) {
      toast.push(t('settings.toast.resetFailed', { msg: message(e) }), 'error')
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <Card title={t('settings.modules')}>
        <p className="mb-3 text-xs text-slate-500">{t('settings.modulesDesc')}</p>
        <table className="tbl">
          <thead>
            <tr>
              <th>{t('settings.col.module')}</th>
              <th>{t('settings.col.vendor')}</th>
              <th>{t('settings.col.series')}</th>
              <th>{t('settings.col.transport')}</th>
              <th>{t('settings.col.port')}</th>
              <th>{t('settings.availability')}</th>
              <th className="text-right">{t('common.enabled')}</th>
            </tr>
          </thead>
          <tbody>
            {protocols.map((p) => {
              const enabled = form.enabledProtocols.includes(p.id) && p.simulatorAvailable
              return (
                <tr key={p.id}>
                  <td className="font-medium text-slate-200">{p.displayName}</td>
                  <td className="text-slate-500">{p.vendor}</td>
                  <td className="text-xs">{p.series.slice(0, 3).join(', ') || '-'}</td>
                  <td className="font-mono text-xs">{p.transports.join(', ')}</td>
                  <td className="font-mono text-xs">{p.defaultPort}</td>
                  <td>
                    <span className={`badge ${p.simulatorAvailable ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-500'}`}>
                      {p.simulatorAvailable ? t('settings.available') : t('settings.planned')}
                    </span>
                  </td>
                  <td className="text-right">
                    <button
                      onClick={() => toggleProtocol(p.id)}
                      disabled={!p.simulatorAvailable}
                      className={`btn ${enabled ? 'btn-primary' : 'btn-ghost'}`}
                    >
                      {enabled ? 'ON' : 'OFF'}
                    </button>
                  </td>
                </tr>
              )
            })}
            {protocols.length === 0 && (
              <tr>
                <td colSpan={7} className="py-10 text-center text-slate-500">
                  {t('common.loading')}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </Card>

      <OpcUaCard form={form} patch={patch} />

      <div className="grid gap-4 lg:grid-cols-2">
        <Card title={t('settings.runtime')}>
          <div className="space-y-3 text-sm">
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.runtime.auto')}</span>
              <input
                type="checkbox"
                checked={form.autoRefresh}
                onChange={(e) => patch({ autoRefresh: e.target.checked })}
                className="accent-cyan-500"
              />
            </label>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.runtime.interval')}</span>
              <input
                className="field w-24 font-mono"
                value={form.refreshIntervalMs}
                onChange={(e) => patch({ refreshIntervalMs: Number(e.target.value) || 0 })}
              />
            </label>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.runtime.buffer')}</span>
              <input
                className="field w-24 font-mono"
                value={form.logBufferLimit}
                onChange={(e) => patch({ logBufferLimit: Number(e.target.value) || 0 })}
              />
            </label>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.runtime.restore')}</span>
              <input
                type="checkbox"
                checked={form.restoreOnStartup}
                onChange={(e) => patch({ restoreOnStartup: e.target.checked })}
                className="accent-cyan-500"
              />
            </label>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('cli.logLevel')}</span>
              <select className="field w-36" value={form.logLevel} onChange={(e) => patch({ logLevel: e.target.value })}>
                {['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical', 'None'].map((l) => (
                  <option key={l}>{l}</option>
                ))}
              </select>
            </label>
          </div>
        </Card>

        <Card title={t('settings.backend')}>
          <div className="space-y-3 text-sm">
            <label className="block text-xs text-slate-400">
              {t('settings.backend.api')}
              <input
                className="field mt-1 w-full font-mono text-slate-400"
                value={form.restApiBaseUrl}
                readOnly
              />
            </label>
            <label className="block text-xs text-slate-400">
              {t('settings.backend.live')}
              <input
                className="field mt-1 w-full font-mono text-slate-400"
                value={form.hubUrl}
                readOnly
              />
            </label>
            <p className="text-[11px] leading-relaxed text-slate-500">{t('settings.backend.hint')}</p>
          </div>
        </Card>
      </div>

      <div className="flex justify-end gap-2">
        <button className="btn btn-ghost" onClick={() => void onReset()} disabled={busy}>
          {t('common.reset')}
        </button>
        <button className="btn btn-primary" onClick={() => void onSave()} disabled={busy}>
          {busy && <span className="spinner" aria-hidden="true" />}
          {t('settings.save')}
        </button>
      </div>
    </>
  )
}
