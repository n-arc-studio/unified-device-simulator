import { useState } from 'react'
import { Modal } from './Modal'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'

/** 自分のパスワード変更モーダル (#72)。成功後はセッションが維持される（サーバー側で Cookie を再発行）。 */
export function PasswordModal({ onClose }: { onClose: () => void }) {
  const { t } = useI18n()
  const toast = useToast()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [busy, setBusy] = useState(false)

  const error =
    next === '' || current === ''
      ? null
      : next.length < 8
        ? t('auth.passwordTooShort')
        : next !== confirm
          ? t('auth.passwordMismatch')
          : null

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (error) return
    setBusy(true)
    try {
      await api.changePassword(current, next)
      toast.push(t('auth.toast.passwordChanged'), 'success')
      onClose()
    } catch (err) {
      toast.push(t('auth.toast.saveFailed', { msg: err instanceof Error ? err.message : String(err) }), 'error')
      setBusy(false)
    }
  }

  return (
    <Modal title={t('auth.changePassword')} onClose={onClose} width="max-w-sm">
      <form onSubmit={(e) => void submit(e)} className="space-y-3">
        <label className="block text-xs text-slate-400">
          {t('auth.currentPassword')}
          <input className="field mt-1 w-full" type="password" value={current} onChange={(e) => setCurrent(e.target.value)} autoComplete="current-password" autoFocus required />
        </label>
        <label className="block text-xs text-slate-400">
          {t('auth.newPassword')}
          <input className="field mt-1 w-full" type="password" value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" required />
        </label>
        <label className="block text-xs text-slate-400">
          {t('auth.confirmPassword')}
          <input className="field mt-1 w-full" type="password" value={confirm} onChange={(e) => setConfirm(e.target.value)} autoComplete="new-password" required />
        </label>
        {error && (
          <p role="alert" className="rounded-md border border-err/40 bg-err/10 px-3 py-2 text-xs text-err">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2 pt-2">
          <button type="button" className="btn btn-ghost" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button type="submit" className="btn btn-primary" disabled={busy || error !== null}>
            {busy ? t('common.loading') : t('auth.changePassword')}
          </button>
        </div>
      </form>
    </Modal>
  )
}
