import { useMemo, useState } from 'react'
import { Card } from '../components/ui'
import { useToast } from '../toast-context'
import { useI18n, locales } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import { useDeviceTypeCounts } from '../use-device-types'
import { ApiError } from '../api/client'
import type { UiSettingsDto } from '../api/types'

/** `opcua.range` の入力プリセット。既定値は 100。 */
const RANGE_PRESETS = [10, 100, 1000]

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
function OpcUaCard({
  form,
  patch,
  rangeError,
}: {
  form: UiSettingsDto
  patch: (p: Partial<UiSettingsDto>) => void
  rangeError: string | null
}) {
  const { opcua, sims } = useAppState()
  const { t, intl } = useI18n()
  const ua = form.opcua ?? {
    enabled: false,
    port: 4840,
    range: 100,
    bindAddress: 'localhost',
    writeAccess: false,
    allowInsecure: false,
    pkiRoot: null,
  }

  // 公開ノード数の概算 = 起動中シミュレータ数 × デバイス種別数 × range。
  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const simProtocols = useMemo(() => running.map((s) => s.protocol), [running])
  const typeCounts = useDeviceTypeCounts(simProtocols)
  const estimate = useMemo(() => {
    if (!typeCounts || running.length === 0 || ua.range < 1) return null
    const totalTypes = running.reduce((sum, s) => sum + (typeCounts[s.protocol.toLowerCase()] ?? 0), 0)
    if (totalTypes === 0) return null
    const avg = Math.round(totalTypes / running.length)
    const nodes = totalTypes * Math.max(ua.range, 0)
    const nf = new Intl.NumberFormat(intl)
    return t('settings.opcua.rangeEstimate', {
      sims: running.length,
      avg: nf.format(avg),
      range: nf.format(ua.range),
      nodes: nf.format(nodes),
    })
  }, [typeCounts, running, ua.range, t, intl])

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
          <div>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.opcua.bindAddress')}</span>
              <input
                className="field w-40 font-mono"
                value={ua.bindAddress}
                onChange={(e) => patch({ opcua: { ...ua, bindAddress: e.target.value } })}
              />
            </label>
            <p className="mt-1 text-[11px] leading-relaxed text-slate-500">{t('settings.opcua.bindAddressHint')}</p>
          </div>
          <div>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.opcua.writeAccess')}</span>
              <input
                type="checkbox"
                checked={ua.writeAccess}
                onChange={(e) => patch({ opcua: { ...ua, writeAccess: e.target.checked } })}
                className="accent-cyan-500"
              />
            </label>
            <p className="mt-1 text-[11px] leading-relaxed text-slate-500">{t('settings.opcua.writeAccessHint')}</p>
          </div>
          <div>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.opcua.allowInsecure')}</span>
              <input
                type="checkbox"
                checked={ua.allowInsecure}
                onChange={(e) => patch({ opcua: { ...ua, allowInsecure: e.target.checked } })}
                className="accent-cyan-500"
              />
            </label>
            <p className="mt-1 text-[11px] leading-relaxed text-slate-500">{t('settings.opcua.allowInsecureHint')}</p>
          </div>
          <div>
            <label className="flex items-center justify-between">
              <span className="text-slate-300">{t('settings.opcua.range')}</span>
              <input
                className="field w-24 font-mono"
                type="number"
                min={1}
                step={1}
                aria-invalid={rangeError !== null}
                aria-describedby={rangeError ? 'opcua-range-err' : undefined}
                value={ua.range}
                onChange={(e) => patch({ opcua: { ...ua, range: Number(e.target.value) || 0 } })}
              />
            </label>
            <div className="mt-2 flex items-center gap-1" role="group" aria-label={t('settings.opcua.rangePreset')}>
              {RANGE_PRESETS.map((preset) => (
                <button
                  key={preset}
                  type="button"
                  aria-pressed={ua.range === preset}
                  className={`btn btn-ghost ${ua.range === preset ? 'ring-1 ring-accent-500' : ''}`}
                  onClick={() => patch({ opcua: { ...ua, range: preset } })}
                >
                  {new Intl.NumberFormat(intl).format(preset)}
                </button>
              ))}
            </div>
            {rangeError && (
              <p id="opcua-range-err" className="mt-1 text-[11px] text-err">
                {rangeError}
              </p>
            )}
            <p className="mt-2 text-[11px] leading-relaxed text-slate-500">{t('settings.opcua.rangeHint')}</p>
            {estimate && (
              <p className="mt-1 font-mono text-[11px] leading-relaxed text-slate-400">
                {estimate}
                <span className="mt-1 block text-slate-500">{t('settings.opcua.rangeActual')}</span>
              </p>
            )}
          </div>
          <label className="block text-xs text-slate-400">
            {t('settings.opcua.pkiRoot')}
            <input
              className="field mt-1 w-full font-mono"
              placeholder={t('settings.opcua.pkiRootPlaceholder')}
              value={ua.pkiRoot ?? ''}
              onChange={(e) => patch({ opcua: { ...ua, pkiRoot: e.target.value === '' ? null : e.target.value } })}
            />
            <span className="mt-1 block text-[11px] leading-relaxed text-slate-500">
              {t('settings.opcua.pkiRootHint')}
            </span>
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

/**
 * サーバー設定を実際に編集するフォーム。読み込み完了後にのみマウントされる。
 * 編集できる項目は OPC UA 公開だけで、他はサーバーから返される値の参照に留める
 * （実効性のない項目を編集させないため）。
 */
function SettingsForm({ settings }: { settings: UiSettingsDto }) {
  const { saveSettings, resetSettings } = useAppState()
  const toast = useToast()
  const { t } = useI18n()
  const [form, setForm] = useState<UiSettingsDto>(settings)
  const [busy, setBusy] = useState(false)

  const patch = (p: Partial<UiSettingsDto>) => setForm((prev) => ({ ...prev, ...p }))

  // サーバーは Range < 1 を例外で弾くので、送信前にここで止める。
  const rangeError = (form.opcua?.range ?? 0) < 1 ? t('settings.opcua.rangeMin') : null

  const onSave = async () => {
    if (rangeError) {
      toast.push(rangeError, 'error')
      return
    }
    setBusy(true)
    try {
      // 保存のたびに新しい revision が返るので、フォームへ引き継ぐ。
      // これをしないと自分の 1 回目の保存と衝突して 2 回目以降が必ず 409 になる (#70)。
      setForm(await saveSettings(form))
      toast.push(t('settings.toast.saved'), 'success')
    } catch (e) {
      // 409 は「他ブラウザが先に保存した」という意味。再読込を促す文言に変える。
      toast.push(
        e instanceof ApiError && e.status === 409 ? t('settings.toast.conflict') : t('settings.toast.saveFailed', { msg: message(e) }),
        'error',
      )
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
      <OpcUaCard form={form} patch={patch} rangeError={rangeError} />

      <div className="flex justify-end gap-2">
        <button className="btn btn-ghost" onClick={() => void onReset()} disabled={busy}>
          {t('common.reset')}
        </button>
        <button className="btn btn-primary" onClick={() => void onSave()} disabled={busy || rangeError !== null}>
          {busy && <span className="spinner" aria-hidden="true" />}
          {t('settings.save')}
        </button>
      </div>
    </>
  )
}
