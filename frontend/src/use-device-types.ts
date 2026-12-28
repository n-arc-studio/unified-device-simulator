import { useEffect, useMemo, useState } from 'react'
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

/**
 * 指定プロトコル群のデバイス種別数。1 件でも未取得の間は null を返す。
 * OPC UA の公開ノード数概算のように、種別の一覧ではなく個数だけが欲しい場合に使う。
 */
export function useDeviceTypeCounts(protocols: readonly string[]): Record<string, number> | null {
  const key = useMemo(() => [...new Set(protocols.map((p) => p.toLowerCase()))].sort().join(','), [protocols])
  const [fetched, setFetched] = useState<{ key: string; counts: Record<string, number> } | null>(null)

  useEffect(() => {
    if (!key) return
    const list = key.split(',')
    let active = true
    void Promise.all(
      list.map(async (protocol) => {
        const k = cacheKey(protocol)
        const hit = cache.get(k)
        if (hit) return hit
        const pending = inflight.get(k) ?? api.devices(protocol)
        inflight.set(k, pending)
        try {
          const types = await pending
          cache.set(k, types)
          return types
        } finally {
          inflight.delete(k)
        }
      }),
    ).then(
      (all) => {
        if (!active) return
        const counts: Record<string, number> = {}
        list.forEach((protocol, i) => {
          counts[protocol] = all[i].length
        })
        setFetched({ key, counts })
      },
      // 取得に失敗したときはプレビューを出さない（種別数を知らないまま数字だけ見せない）。
      () => undefined,
    )
    return () => {
      active = false
    }
  }, [key])

  if (!key) return {}
  if (fetched && fetched.key === key) return fetched.counts
  return null
}
