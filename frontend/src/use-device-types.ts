import { useEffect, useState } from 'react'
import { api } from './api/client'
import type { DeviceInfoDto } from './api/types'

/** プロトコル+シリーズ単位の取得済みカタログ。画面をまたいで使い回す。 */
const cache = new Map<string, DeviceInfoDto[]>()
const inflight = new Map<string, Promise<DeviceInfoDto[]>>()

function cacheKey(protocol: string, series?: string | null): string {
  return `${protocol.toLowerCase()}|${(series ?? '').toLowerCase()}`
}

/**
 * 対象プロトコル（+ シリーズ）が実在させるデバイス種別一覧。
 * 取得中・未取得・取得失敗時は null を返すので、呼び出し側は自由入力へフォールバックできる。
 */
export function useDeviceTypes(protocol?: string | null, series?: string | null): DeviceInfoDto[] | null {
  const key = protocol ? cacheKey(protocol, series) : ''
  const [fetched, setFetched] = useState<{ key: string; types: DeviceInfoDto[] } | null>(null)

  useEffect(() => {
    if (!key || !protocol || cache.has(key)) return
    let active = true
    let pending = inflight.get(key)
    if (!pending) {
      pending = api.devices(protocol, series ?? undefined)
      inflight.set(key, pending)
    }
    pending.then(
      (list) => {
        cache.set(key, list)
        inflight.delete(key)
        if (active) setFetched({ key, types: list })
      },
      () => {
        inflight.delete(key)
      },
    )
    return () => {
      active = false
    }
  }, [key, protocol, series])

  if (!key) return null
  if (fetched && fetched.key === key) return fetched.types
  return cache.get(key) ?? null
}
