import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { AuthCtx, type AuthStatus } from '../auth-context'
import { api, ApiError } from '../api/client'
import type { AuthUserDto } from '../api/types'

/**
 * ルートの認証プロバイダ (#72)。
 * 起動時に /auth/me を確認し、未認証なら画面全体をログイン表示に切り替える。
 * ApiClient が 401 を検出して発火する `uds-unauthorized` も購読し、セッション切れに追従する。
 */
export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>('checking')
  const [user, setUser] = useState<AuthUserDto | null>(null)

  const apply = useCallback((next: AuthUserDto | null) => {
    setUser(next)
    setStatus(next ? 'authenticated' : 'anonymous')
  }, [])

  useEffect(() => {
    api
      .me()
      .then((u) => apply(u))
      .catch(() => apply(null))
  }, [apply])

  useEffect(() => {
    const onUnauthorized = () => apply(null)
    window.addEventListener('uds-unauthorized', onUnauthorized)
    return () => window.removeEventListener('uds-unauthorized', onUnauthorized)
  }, [apply])

  const login = useCallback(
    async (userName: string, password: string) => {
      const u = await api.login(userName, password)
      apply(u)
    },
    [apply],
  )

  const logout = useCallback(async () => {
    try {
      await api.logout()
    } catch (e) {
      // ログアウト応答に失敗しても、ここでは強制的に未認証へ戻す。
      if (!(e instanceof ApiError)) throw e
    }
    apply(null)
  }, [apply])

  return (
    <AuthCtx.Provider
      value={{
        status,
        user,
        isAdmin: user?.roles.includes('admin') ?? false,
        canOperate: user?.roles.some((r) => r === 'admin' || r === 'operator') ?? false,
        login,
        logout,
      }}
    >
      {children}
    </AuthCtx.Provider>
  )
}
