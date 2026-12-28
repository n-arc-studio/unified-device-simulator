import { useState } from 'react'
import { useAuth } from '../auth-context'
import { useI18n } from '../i18n/locale-context'
import { ApiError } from '../api/client'

/**
 * ログイン画面 (#72)。全画面に覆いかぶさる形で表示し、認証が通るまで本体 UI には到達できない。
 */
export default function Login() {
  const { t } = useI18n()
  const { login } = useAuth()
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await login(userName, password)
    } catch (err) {
      setError(err instanceof ApiError && err.status === 401 ? t('auth.invalid') : (err instanceof Error ? err.message : String(err)))
      setBusy(false)
    }
  }

  return (
    <div className="grid-bg flex h-full items-center justify-center p-4">
      <form
        onSubmit={(e) => void submit(e)}
        className="w-full max-w-sm rounded-lg border border-line bg-ink-900/90 p-6 shadow-2xl backdrop-blur"
      >
        <div className="mb-5 flex items-center gap-3">
          <div className="flex h-9 w-9 items-center justify-center rounded-md bg-accent-600 font-mono text-sm font-bold text-ink-950">
            UDS
          </div>
          <div>
            <div className="text-sm font-bold text-slate-100">{t('app.title')}</div>
            <div className="text-[11px] text-slate-500">{t('auth.subtitle')}</div>
          </div>
        </div>

        <label className="mb-3 block text-xs text-slate-400">
          {t('auth.user')}
          <input
            className="field mt-1 w-full"
            value={userName}
            onChange={(e) => setUserName(e.target.value)}
            autoFocus
            autoComplete="username"
            required
          />
        </label>
        <label className="mb-4 block text-xs text-slate-400">
          {t('auth.password')}
          <input
            className="field mt-1 w-full"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            autoComplete="current-password"
            required
          />
        </label>

        {error && (
          <p role="alert" className="mb-4 rounded-md border border-err/40 bg-err/10 px-3 py-2 text-xs text-err">
            {error}
          </p>
        )}

        <button type="submit" className="btn btn-primary w-full justify-center" disabled={busy}>
          {busy ? t('common.loading') : t('auth.login')}
        </button>
        <p className="mt-4 text-[11px] leading-relaxed text-slate-500">{t('auth.hint')}</p>
      </form>
    </div>
  )
}
