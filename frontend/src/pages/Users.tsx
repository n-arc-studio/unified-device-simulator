import { useCallback, useEffect, useState } from 'react'
import { Card } from '../components/ui'
import { Modal } from '../components/Modal'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAuth } from '../auth-context'
import { api } from '../api/client'
import type { UserDto } from '../api/types'

/** 組み込みロール (#72)。サーバー側の SimulatorRoles.BuiltIn と対応する。 */
const ROLES = ['admin', 'operator', 'viewer']

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

/** ユーザー管理ページ (#72)。admin 専用。一覧 / 作成 / ロール変更 / パスワード再設定 / 削除。 */
export default function Users() {
  const { t } = useI18n()
  const toast = useToast()
  const { user: me } = useAuth()

  const [users, setUsers] = useState<UserDto[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)

  const [createOpen, setCreateOpen] = useState(false)
  const [resetFor, setResetFor] = useState<UserDto | null>(null)

  const reload = useCallback(() => {
    api
      .users()
      .then((list) => {
        setUsers(list)
        setLoadError(null)
      })
      .catch((e) => setLoadError(message(e)))
  }, [])

  useEffect(() => reload(), [reload])

  const fail = (e: unknown, fallbackKey: 'auth.toast.loadFailed' | 'auth.toast.saveFailed' | 'auth.toast.deleteFailed') =>
    toast.push(t(fallbackKey, { msg: message(e) }), 'error')

  const toggleRole = async (u: UserDto, role: string, on: boolean) => {
    const next = on ? [...u.roles, role] : u.roles.filter((r) => r !== role)
    try {
      await api.replaceUserRoles(u.id, next)
      toast.push(t('auth.toast.rolesUpdated'), 'success')
      reload()
    } catch (e) {
      fail(e, 'auth.toast.saveFailed')
    }
  }

  const remove = async (u: UserDto) => {
    if (!window.confirm(t('auth.deleteConfirm', { name: u.userName }))) return
    try {
      await api.deleteUser(u.id)
      toast.push(t('auth.toast.deleted'), 'success')
      reload()
    } catch (e) {
      fail(e, 'auth.toast.deleteFailed')
    }
  }

  return (
    <div className="space-y-4">
      <Card
        title={t('auth.usersTitle')}
        actions={
          <button className="btn btn-primary" onClick={() => setCreateOpen(true)}>
            {t('auth.create')}
          </button>
        }
      >
        <p className="mb-3 text-xs text-slate-500">{t('auth.usersDesc')}</p>

        {loadError && (
          <p role="alert" className="mb-3 rounded-md border border-err/40 bg-err/10 px-3 py-2 text-xs text-err">
            {loadError}
          </p>
        )}

        <div className="scroll-thin overflow-auto">
          <table className="tbl">
            <thead>
              <tr>
                <th>{t('auth.col.user')}</th>
                <th>{t('auth.col.roles')}</th>
                <th className="w-40 text-right">{t('auth.col.actions')}</th>
              </tr>
            </thead>
            <tbody>
              {users.map((u) => (
                <tr key={u.id}>
                  <td className="font-mono text-[11px] text-slate-200">
                    {u.userName}
                    {me?.id === u.id && <span className="ml-2 text-[10px] text-slate-500">({t('auth.self')})</span>}
                  </td>
                  <td>
                    <div className="flex flex-wrap gap-2">
                      {ROLES.map((role) => (
                        <label key={role} className="flex items-center gap-1 text-[11px] text-slate-300">
                          <input
                            type="checkbox"
                            checked={u.roles.includes(role)}
                            onChange={(e) => void toggleRole(u, role, e.target.checked)}
                          />
                          {role}
                        </label>
                      ))}
                    </div>
                  </td>
                  <td className="text-right">
                    <button className="btn btn-ghost" onClick={() => setResetFor(u)}>
                      {t('auth.resetPassword')}
                    </button>
                    <button className="btn btn-ghost text-err" onClick={() => void remove(u)} disabled={me?.id === u.id}>
                      {t('auth.delete')}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      {createOpen && (
        <CreateUserModal
          onClose={() => setCreateOpen(false)}
          onCreated={() => {
            setCreateOpen(false)
            reload()
          }}
          onError={(e) => fail(e, 'auth.toast.saveFailed')}
        />
      )}

      {resetFor && (
        <ResetPasswordModal
          target={resetFor}
          onClose={() => setResetFor(null)}
          onDone={() => {
            setResetFor(null)
            toast.push(t('auth.toast.passwordReset'), 'success')
          }}
          onError={(e) => fail(e, 'auth.toast.saveFailed')}
        />
      )}
    </div>
  )
}

function CreateUserModal({
  onClose,
  onCreated,
  onError,
}: {
  onClose: () => void
  onCreated: () => void
  onError: (e: unknown) => void
}) {
  const { t } = useI18n()
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [roles, setRoles] = useState<string[]>(['viewer'])
  const [busy, setBusy] = useState(false)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    try {
      await api.createUser({ userName, password, roles })
      onCreated()
    } catch (err) {
      onError(err)
      setBusy(false)
    }
  }

  return (
    <Modal title={t('auth.create')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} className="space-y-3">
        <label className="block text-xs text-slate-400">
          {t('auth.user')}
          <input className="field mt-1 w-full" value={userName} onChange={(e) => setUserName(e.target.value)} autoFocus required />
        </label>
        <label className="block text-xs text-slate-400">
          {t('auth.newPassword')}
          <input
            className="field mt-1 w-full"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            minLength={8}
            required
          />
        </label>
        <div className="text-xs text-slate-400">
          {t('auth.col.roles')}
          <div className="mt-1 flex gap-3">
            {ROLES.map((role) => (
              <label key={role} className="flex items-center gap-1 text-slate-300">
                <input
                  type="checkbox"
                  checked={roles.includes(role)}
                  onChange={(e) => setRoles((prev) => (e.target.checked ? [...prev, role] : prev.filter((r) => r !== role)))}
                />
                {role}
              </label>
            ))}
          </div>
        </div>
        <div className="flex justify-end gap-2 pt-2">
          <button type="button" className="btn btn-ghost" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button type="submit" className="btn btn-primary" disabled={busy}>
            {busy ? t('common.loading') : t('auth.create')}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function ResetPasswordModal({
  target,
  onClose,
  onDone,
  onError,
}: {
  target: UserDto
  onClose: () => void
  onDone: () => void
  onError: (e: unknown) => void
}) {
  const { t } = useI18n()
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    try {
      await api.resetUserPassword(target.id, password)
      onDone()
    } catch (err) {
      onError(err)
      setBusy(false)
    }
  }

  return (
    <Modal title={t('auth.resetPassword')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} className="space-y-3">
        <p className="text-xs text-slate-400">{t('auth.resetHint', { name: target.userName })}</p>
        <label className="block text-xs text-slate-400">
          {t('auth.newPassword')}
          <input
            className="field mt-1 w-full"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            minLength={8}
            autoFocus
            required
          />
        </label>
        <div className="flex justify-end gap-2 pt-2">
          <button type="button" className="btn btn-ghost" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button type="submit" className="btn btn-primary" disabled={busy}>
            {busy ? t('common.loading') : t('auth.resetPassword')}
          </button>
        </div>
      </form>
    </Modal>
  )
}
