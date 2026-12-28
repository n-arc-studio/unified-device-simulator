import { createContext, useContext } from 'react'
import type { AuthUserDto } from './api/types'

/** 認証状態 (#72)。checking は起動時の /auth/me 確認中。 */
export type AuthStatus = 'checking' | 'anonymous' | 'authenticated'

export interface AuthState {
  status: AuthStatus
  user: AuthUserDto | null
  /** admin ロール。UI のユーザー管理・CLI などの表示制御に使う (#72)。 */
  isAdmin: boolean
  /** admin / operator。書き込み系ボタンの表示制御に使う (#72)。 */
  canOperate: boolean
  login: (userName: string, password: string) => Promise<void>
  logout: () => Promise<void>
}

export const AuthCtx = createContext<AuthState | null>(null)

export function useAuth(): AuthState {
  const ctx = useContext(AuthCtx)
  if (!ctx) throw new Error('useAuth must be used within AuthProvider')
  return ctx
}
