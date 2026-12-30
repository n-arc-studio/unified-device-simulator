import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { AppCtx, type AppState, type ExecutionEntry, type SimProfile, type SimulatorRow, type WatchEntry } from './app-context'
import { byteOrders, defaultSizeFor, readFormats, type ByteOrderName, type ReadFormat } from './format'
import { ApiClient, ApiError, DEFAULT_API_BASE } from './api/client'
import { LiveConnection } from './api/live'
import type {
  LogEntryDto,
  RuntimeStatsDto,
  SimulatorDto,
  SimulatorProfileDto,
  StartSimulatorRequest,
  UiSettingsDto,
} from './api/types'
import { useI18n } from './i18n/locale-context'
import { useToast } from './toast-context'

const WATCH_KEY = 'pls.watch'
const HISTORY_LEN = 40
const EXECUTION_LEN = 200
const OUTPUT_LEN = 10_000
/** 構成保存の trailing デバウンス。連続編集を 1 回の PUT にまとめる (#71)。 */
const PROFILE_PERSIST_DELAY_MS = 400

/** 監視エントリの既定書式。ビットデバイスらしいアドレスは `bool` にする (#74)。対象シミュレーターは行単位 (#98)。 */
function watchEntry(addr: string, simulatorId = '', format: ReadFormat = 'ushort'): WatchEntry {
  return { addr, simulatorId, format, size: defaultSizeFor(format), byteOrder: 'little' }
}

const defaultWatch: WatchEntry[] = [
  watchEntry('D100'),
  watchEntry('D101'),
  watchEntry('M0', '', 'bool'),
  watchEntry('M1', '', 'bool'),
]

/**
 * `pls.watch` を読み出す (#74)。
 * 旧形式（文字列配列）はマイグレーションせず既定値へ戻す。書式情報を推測できないため。
 */
function loadWatch(): WatchEntry[] {
  try {
    const raw = localStorage.getItem(WATCH_KEY)
    if (!raw) return defaultWatch
    const parsed: unknown = JSON.parse(raw)
    if (!Array.isArray(parsed)) return defaultWatch
    const list: WatchEntry[] = []
    for (const item of parsed) {
      if (typeof item === 'string') return defaultWatch // 旧形式
      if (typeof item !== 'object' || item === null) continue
      const e = item as Partial<WatchEntry>
      if (typeof e.addr !== 'string' || e.addr.trim() === '') continue
      const format = readFormats.includes(e.format as ReadFormat) ? (e.format as ReadFormat) : 'ushort'
      const size = typeof e.size === 'number' && e.size >= 1 && e.size <= 8 ? Math.trunc(e.size) : defaultSizeFor(format)
      const byteOrder = byteOrders.includes(e.byteOrder as ByteOrderName) ? (e.byteOrder as ByteOrderName) : 'little'
      // 旧形式（行単位 simulatorId なし）は未設定のまま許容する (#98)
      const simulatorId = typeof e.simulatorId === 'string' ? e.simulatorId : ''
      list.push({ addr: e.addr.trim().toUpperCase(), simulatorId, format, size, byteOrder })
    }
    return list.length > 0 ? list : defaultWatch
  } catch {
    return defaultWatch
  }
}

function saveWatch(list: WatchEntry[]): void {
  try {
    localStorage.setItem(WATCH_KEY, JSON.stringify(list))
  } catch {
    // ストレージエラー（プライベートモード等）は無視
  }
}

/** サーバーの構成一覧をフロントの型へ落とす。`position` は並び順そのものなので型に持たせない (#71)。 */
function fromProfileDto(list: SimulatorProfileDto[]): SimProfile[] {
  return list.map((p) => ({
    id: p.id,
    protocol: p.protocol,
    series: p.series ?? null,
    tcp: p.tcp ?? null,
    udp: p.udp ?? null,
  }))
}

/** フロントの構成一覧を PUT 用の DTO へ。並び順を `position` に焼き直す。 */
function toProfileDto(list: readonly SimProfile[]): SimulatorProfileDto[] {
  return list.map((p, i) => ({
    id: p.id,
    protocol: p.protocol,
    series: p.series ?? null,
    tcp: p.tcp ?? null,
    udp: p.udp ?? null,
    position: i,
  }))
}

/**
 * プロファイルと起動中インスタンスを `(protocol, series, tcp, udp)` 一致で紐付ける (#71)。
 * 従来は `localStorage` の `serverId` に書き込んでいたが、共有モデルでは他クライアントが
 * 起動したインスタンスを再現できないため、毎回この導出値で判定する。
 * first-match-wins + claimed セットで、同一インスタンスを複数プロファイルが奪い合わない。
 * `tcp` が null（OS 払い出し）のインスタンスは特定できないため紐付けない。
 */
function resolveLinks(profiles: readonly SimProfile[], list: readonly SimulatorDto[]): Map<string, SimulatorDto> {
  const claimed = new Set<string>()
  const links = new Map<string, SimulatorDto>()
  for (const p of profiles) {
    if (p.tcp === null) continue
    const live = list.find(
      (s) =>
        !claimed.has(s.id) &&
        s.protocol === p.protocol &&
        (s.series ?? null) === p.series &&
        s.tcp === p.tcp &&
        (s.udp ?? null) === p.udp,
    )
    if (!live) continue
    claimed.add(live.id)
    links.set(p.id, live)
  }
  return links
}

const emptyStats: RuntimeStatsDto = {
  systemOnline: false,
  runningCount: 0,
  totalCount: 0,
  connections: 0,
  readOperations: 0,
  writeOperations: 0,
  throughputPerSec: 0,
  sampledAt: new Date(0).toISOString(),
}

/**
 * アプリ全体の状態。REST で初期化し、SignalR でリアルタイム更新する (#33)。
 */
export function AppStateProvider({ children }: { children: ReactNode }) {
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [liveConnected, setLiveConnected] = useState(false)
  const [version, setVersion] = useState<string | null>(null)

  const [protocols, setProtocols] = useState<AppState['protocols']>([])
  const [settings, setSettings] = useState<AppState['settings']>(null)
  const [opcua, setOpcua] = useState<AppState['opcua']>(null)
  const [profiles, setProfiles] = useState<SimProfile[]>([])
  const [watch, setWatch] = useState<WatchEntry[]>(loadWatch)
  const [serverSims, setServerSims] = useState<SimulatorDto[]>([])
  const [stats, setStats] = useState<RuntimeStatsDto>(emptyStats)
  const [statsHistory, setStatsHistory] = useState<number[]>([])
  const [logs, setLogs] = useState<LogEntryDto[]>([])
  const [executions, setExecutions] = useState<ExecutionEntry[]>([])

  const { t } = useI18n()
  const toast = useToast()

  const apiRef = useRef(new ApiClient(DEFAULT_API_BASE))
  const profilesRef = useRef(profiles)
  const serverSimsRef = useRef(serverSims)

  // --- 構成のサーバー保存 (#71) ------------------------------------------
  // localStorage は使わない。連続編集を 400ms の trailing デバウンスで 1 本の PUT にまとめ、
  // PUT 同士はチェーンで直列化して後着が逆順で確定するのを防ぐ。
  const persistTimer = useRef<number | null>(null)
  const persistChain = useRef<Promise<unknown>>(Promise.resolve())

  const cancelPersist = useCallback(() => {
    if (persistTimer.current !== null) {
      window.clearTimeout(persistTimer.current)
      persistTimer.current = null
    }
  }, [])

  const persistProfiles = useCallback(() => {
    cancelPersist()
    persistTimer.current = window.setTimeout(() => {
      persistTimer.current = null
      const snapshot = toProfileDto(profilesRef.current)
      persistChain.current = persistChain.current
        .then(() => apiRef.current.saveProfiles(snapshot))
        .then((saved) => {
          // サーバーが採番し直した並び順を引き継ぐ。
          const next = fromProfileDto(saved)
          profilesRef.current = next
          setProfiles(next)
          setError(null)
        })
        .catch((e: unknown) => {
          const conflict = e instanceof ApiError && e.status === 409
          const message = conflict ? t('profiles.toast.conflict') : e instanceof Error ? e.message : String(e)
          toast.push(conflict ? message : t('profiles.toast.saveFailed', { msg: message }), conflict ? 'warn' : 'error')
          setError(message)
        })
    }, PROFILE_PERSIST_DELAY_MS)
  }, [cancelPersist, t, toast])

  useEffect(() => cancelPersist, [cancelPersist])

  // ref を state より先に同期する。effect 待ちだと、起動直後の連続操作が
  // 「まだ起動していない」判定になり、同じエンドポイントへ多重起動する。
  const setProfilesSync = useCallback(
    (updater: (prev: SimProfile[]) => SimProfile[]) => {
      const next = updater(profilesRef.current)
      profilesRef.current = next
      setProfiles(next)
      persistProfiles()
    },
    [persistProfiles],
  )

  const setServerSimsSync = useCallback((updater: (prev: SimulatorDto[]) => SimulatorDto[]) => {
    const next = updater(serverSimsRef.current)
    serverSimsRef.current = next
    setServerSims(next)
  }, [])

  const pushStats = useCallback((s: RuntimeStatsDto) => {
    setStats(s)
    setStatsHistory((prev) => [...prev, s.throughputPerSec].slice(-HISTORY_LEN))
  }, [])

  /** OPC UA 公開の状態を再取得する。サーバーが非対応の場合は null のままにする (#47)。 */
  const refreshOpcUa = useCallback(async () => {
    try {
      setOpcua(await apiRef.current.getOpcUa())
    } catch {
      setOpcua(null)
    }
  }, [])

  const mergeLogs = useCallback((incoming: LogEntryDto[]) => {
    setLogs((prev) => {
      const byId = new Map(prev.map((l) => [l.id, l]))
      for (const l of incoming) byId.set(l.id, l)
      return Array.from(byId.values())
        .sort((a, b) => a.id - b.id)
        .slice(-5000)
    })
  }, [])

  /** プロファイルと起動中インスタンスの紐付きを導出する。行の組み立てと同じ規則を使う。 */
  const liveFor = useCallback(
    (profileId: string) => resolveLinks(profilesRef.current, serverSimsRef.current).get(profileId),
    [],
  )

  // --- 初期ロード -------------------------------------------------------
  useEffect(() => {
    let cancelled = false
    const a = apiRef.current

    async function init() {
      try {
        const [protos, sims, st, logList, cfg, ua, savedProfiles, hlt] = await Promise.all([
          a.protocols(),
          a.listSimulators(),
          a.stats(),
          a.logs({ take: 500 }),
          a.getSettings().catch(() => null),
          a.getOpcUa().catch(() => null),
          a.getProfiles().catch(() => null),
          a.health().catch(() => null),
        ])
        if (cancelled) return
        setVersion(hlt?.version ?? null)
        setProtocols(protos)
        setServerSimsSync(() => sims)
        setStats(st)
        setLogs(logList)
        setSettings(cfg)
        setOpcua(ua)
        if (savedProfiles) {
          const loaded = fromProfileDto(savedProfiles)
          profilesRef.current = loaded
          setProfiles(loaded)
        }
        setError(null)
      } catch (e) {
        if (cancelled) return
        setError(e instanceof ApiError ? e.message : String(e))
      } finally {
        if (!cancelled) setReady(true)
      }
    }

    void init()
    return () => {
      cancelled = true
    }
  }, [setServerSimsSync])

  // --- SignalR ----------------------------------------------------------
  useEffect(() => {
    const live = new LiveConnection('/hubs/live', {
      onLog: (entry) => mergeLogs([entry]),
      onStats: pushStats,
      onSimulators: (s) => setServerSimsSync(() => s),
      onStatus: (c) => setLiveConnected(c),
    })
    void live.start()
    return () => {
      void live.stop()
    }
  }, [mergeLogs, pushStats, setServerSimsSync])

  // --- 行の組み立て ------------------------------------------------------
  // `serverId` は設定ではなく実行状態なので、構成から毎回導出する (#71)。
  const links = useMemo(() => resolveLinks(profiles, serverSims), [profiles, serverSims])

  const sims = useMemo<SimulatorRow[]>(() => {
    const claimed = new Set<string>()

    const rows: SimulatorRow[] = profiles.map((p) => {
      const live = links.get(p.id)
      if (live) claimed.add(live.id)
      return {
        ...p,
        serverId: live?.id ?? null,
        running: Boolean(live?.running),
        connections: live?.connections ?? 0,
        uptimeSec: live?.uptimeSec ?? 0,
        readOperations: live?.readOperations ?? 0,
        writeOperations: live?.writeOperations ?? 0,
        orphan: false,
      }
    })

    // 他クライアントや CLI が起動したインスタンスも逃さない
    for (const s of serverSims) {
      if (claimed.has(s.id)) continue
      rows.push({
        id: s.id,
        protocol: s.protocol,
        series: s.series,
        tcp: s.tcp,
        udp: s.udp,
        serverId: s.id,
        running: s.running,
        connections: s.connections,
        uptimeSec: s.uptimeSec,
        readOperations: s.readOperations,
        writeOperations: s.writeOperations,
        orphan: true,
      })
    }

    return rows
  }, [profiles, serverSims, links])

  // --- 公開対象の同期 ----------------------------------------------------
  // シミュレータの起動・停止は OPC UA のアドレス空間へ即座に反映される (#47)。
  // 起動台数だけを合図にするため、SignalR の毎秒配信では再取得しない。
  const startedCount = sims.filter((s) => s.running).length
  useEffect(() => {
    if (!ready) return
    void refreshOpcUa()
  }, [ready, startedCount, refreshOpcUa])

  // --- アクション --------------------------------------------------------
  /** 起動中のプロファイル ID。連打による多重起動（＝同一エンドポイントの重複行）を防ぐ。 */
  const startingRef = useRef(new Set<string>())

  const startRow = useCallback(
    async (id: string) => {
      const row = profilesRef.current.find((p) => p.id === id)
      if (!row) throw new ApiError(`プロファイルが見つかりません: ${id}`)
      if (startingRef.current.has(id)) return

      const live = liveFor(id)
      if (live?.running) return

      startingRef.current.add(id)
      try {
        // 停止だけして残ったインスタンスが紐づいている場合は先に片付ける。
        // 放置すると新しい ID で再起動され、同一エンドポイントの行が並ぶ原因になる。
        if (live) {
          await apiRef.current.stopSimulator(live.id).catch(() => undefined)
          setServerSimsSync((prev) => prev.filter((s) => s.id !== live.id))
        }

        const created = await apiRef.current.startSimulator({
          protocol: row.protocol,
          series: row.series,
          tcp: row.tcp,
          udp: row.udp,
          // 構成に保存した値の自動変化ルールを起動時に注入するためのキー (#76)。
          profileId: row.id,
        })
        // 紐付きは `(protocol, series, tcp, udp)` から導出されるので here では記録しない (#71)。
        setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
        setError(null)
      } finally {
        startingRef.current.delete(id)
      }
    },
    [liveFor, setServerSimsSync],
  )

  const stopRow = useCallback(
    async (id: string) => {
      // 紐付きが無い行（他クライアント / CLI 起動分）は行 ID がそのままインスタンス ID。
      const serverId = liveFor(id)?.id ?? id
      await apiRef.current.stopSimulator(serverId)
      setServerSimsSync((prev) => prev.filter((s) => s.id !== serverId))
      setError(null)
    },
    [liveFor, setServerSimsSync],
  )

  const startAll = useCallback(async () => {
    let n = 0
    for (const p of profilesRef.current) {
      if (liveFor(p.id)?.running) continue
      try {
        await startRow(p.id)
        n++
      } catch (e) {
        setError(e instanceof ApiError ? e.message : String(e))
      }
    }
    return n
  }, [liveFor, startRow])

  const stopAll = useCallback(async () => {
    // プロファイルを持たないインスタンス（他クライアント / CLI 起動分）もまとめて停止する。
    const targets = serverSimsRef.current.filter((s) => s.running)
    let n = 0
    for (const s of targets) {
      try {
        await apiRef.current.stopSimulator(s.id)
        setServerSimsSync((prev) => prev.filter((x) => x.id !== s.id))
        n++
      } catch (e) {
        setError(e instanceof ApiError ? e.message : String(e))
      }
    }
    return n
  }, [setServerSimsSync])

  const addSimulator = useCallback(
    async (req: StartSimulatorRequest) => {
      // 構成 ID を先に決めて起動要求へ添える。起動時にその行の値の自動変化ルールが注入される (#76)。
      const profileId = req.profileId ?? `p-${Date.now().toString(36)}`
      const created = await apiRef.current.startSimulator({ ...req, profileId })
      const profile: SimProfile = {
        id: profileId,
        protocol: req.protocol,
        series: req.series ?? null,
        tcp: req.tcp ?? null,
        udp: req.udp ?? null,
      }
      setProfilesSync((prev) => [...prev, profile])
      setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
      setError(null)
      return {
        ...profile,
        serverId: created.id,
        running: created.running,
        connections: created.connections,
        uptimeSec: created.uptimeSec,
        readOperations: created.readOperations,
        writeOperations: created.writeOperations,
        orphan: false,
      }
    },
    [setProfilesSync, setServerSimsSync],
  )

  const removeRow = useCallback(
    async (id: string) => {
      const profile = profilesRef.current.find((p) => p.id === id)
      // プロファイル行は紐づくインスタンス、外部起動行は行 ID がそのままインスタンス ID。
      // どちらの場合もサーバー側を止めないと行が画面に居座り続ける。
      const serverId = liveFor(id)?.id ?? id
      if (serverSimsRef.current.some((s) => s.id === serverId)) {
        await apiRef.current.stopSimulator(serverId).catch(() => undefined)
        setServerSimsSync((prev) => prev.filter((s) => s.id !== serverId))
      }
      if (profile) setProfilesSync((prev) => prev.filter((p) => p.id !== id))
    },
    [liveFor, setProfilesSync, setServerSimsSync],
  )

  const updateRow = useCallback(
    async (id: string, req: StartSimulatorRequest) => {
      const profile = profilesRef.current.find((p) => p.id === id)
      if (!profile) throw new ApiError(`プロファイルが見つかりません: ${id}`)
      if (startingRef.current.has(id)) return
      startingRef.current.add(id)

      const next: SimProfile = {
        ...profile,
        protocol: req.protocol,
        series: req.series ?? null,
        tcp: req.tcp ?? null,
        udp: req.udp ?? null,
      }

      try {
        const live = liveFor(id)

        // 停止中なら設定の保存だけ。起動中なら新しい設定でインスタンスを作り直す。
        if (!live) {
          setProfilesSync((prev) => prev.map((p) => (p.id === id ? next : p)))
          setError(null)
          return
        }

        // 古いインスタンスを先に外してから構成を変える。逆順だと導出された紐付きが
        // 停止直後の古いインスタンスを指して、作り直しが重複する。
        await apiRef.current.stopSimulator(live.id).catch(() => undefined)
        setServerSimsSync((prev) => prev.filter((s) => s.id !== live.id))
        setProfilesSync((prev) => prev.map((p) => (p.id === id ? next : p)))

        const created = await apiRef.current.startSimulator({ ...req, profileId: id })
        setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
        setError(null)
      } finally {
        startingRef.current.delete(id)
      }
    },
    [liveFor, setProfilesSync, setServerSimsSync],
  )

  /** 構成一覧をサーバー側の既定値へ戻す。デバウンス待ちの PUT は取り消して上書きを防ぐ (#71)。 */
  const resetProfiles = useCallback(async () => {
    cancelPersist()
    const saved = await apiRef.current.resetProfiles()
    const next = fromProfileDto(saved)
    profilesRef.current = next
    setProfiles(next)
    setError(null)
  }, [cancelPersist])

  // --- デバイスモニタの監視エントリ --------------------------------------
  // クライアント画面の「監視に追加」とダッシュボードのモニタが同じ一覧を使う。
  // 書式・語数・語順はエントリ単位で持つ (#74)。
  const watchRef = useRef(watch)
  const setWatchSync = useCallback((updater: (prev: WatchEntry[]) => WatchEntry[]) => {
    const next = updater(watchRef.current)
    watchRef.current = next
    saveWatch(next)
    setWatch(next)
  }, [])

  const addWatch = useCallback(
    (addr: string, simulatorId: string, format: ReadFormat = 'ushort', size?: number, byteOrder: ByteOrderName = 'little') => {
      const normalized = addr.trim().toUpperCase()
      // キーは (simulatorId, addr)。同一アドレスの複数シミュレーター監視を許容する (#98)
      if (normalized === '' || watchRef.current.some((w) => w.addr === normalized && w.simulatorId === simulatorId)) return false
      const resolvedSize = size && size >= 1 ? Math.trunc(size) : defaultSizeFor(format)
      setWatchSync((prev) => [{ addr: normalized, simulatorId, format, size: resolvedSize, byteOrder }, ...prev])
      return true
    },
    [setWatchSync],
  )

  const updateWatch = useCallback(
    (simulatorId: string, addr: string, patch: Partial<Omit<WatchEntry, 'addr'>>) => {
      // 対象変更先が同一アドレスを既に見ている場合は無視（行キー (simulatorId, addr) の重複を防ぐ）(#98)
      if (
        patch.simulatorId !== undefined &&
        patch.simulatorId !== simulatorId &&
        watchRef.current.some((w) => w.addr === addr && w.simulatorId === patch.simulatorId)
      )
        return
      setWatchSync((prev) =>
        prev.map((w) => {
          if (w.addr !== addr || w.simulatorId !== simulatorId) return w
          const format = patch.format ?? w.format
          // 書式を変えたら語数を自動決定し直す（呼び出し側が明示的に size を渡せば上書きできる）(#74)
          const size = patch.size !== undefined ? Math.max(1, Math.trunc(patch.size)) : patch.format ? defaultSizeFor(format) : w.size
          return { ...w, ...patch, format, size }
        }),
      )
    },
    [setWatchSync],
  )

  const removeWatch = useCallback(
    (simulatorId: string, addr: string) => setWatchSync((prev) => prev.filter((x) => !(x.addr === addr && x.simulatorId === simulatorId))),
    [setWatchSync],
  )

  const refreshLogs = useCallback(async () => {
    try {
      setLogs(await apiRef.current.logs({ take: 1000 }))
      setError(null)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e))
    }
  }, [])

  const clearLogs = useCallback(async () => {
    const res = await apiRef.current.clearLogs()
    setLogs([])
    return res.cleared
  }, [])

  // --- 実行履歴 (#62, #69) ------------------------------------------------
  // ユーザーが明示的に実行したものだけを積む（読み書き / CLI / HTTP）。
  // デバイスモニタの周期読み取りはここに記録しない —— 1 秒周期 × 複数アドレスで
  // 数分以内に上限が埋まり、明示的な操作が見えなくなるため。
  // 保持はブラウザのメモリのみ。リロードやサーバー再起動で消える。
  const execSeq = useRef(0)
  const pushExecution = useCallback((entry: Omit<ExecutionEntry, 'id' | 'startedAt'>) => {
    execSeq.current += 1
    const item: ExecutionEntry = {
      ...entry,
      id: `e${execSeq.current}`,
      startedAt: new Date().toISOString(),
      // 大きなレスポンスでも 200 件分をメモリに抱えると重いので、1 件あたり 10,000 字で切る。
      output: entry.output.length > OUTPUT_LEN ? `${entry.output.slice(0, OUTPUT_LEN)}\n…` : entry.output,
    }
    setExecutions((prev) => [item, ...prev].slice(0, EXECUTION_LEN))
  }, [])

  const clearExecutions = useCallback(() => setExecutions([]), [])

  const saveSettings = useCallback(async (next: UiSettingsDto) => {
    const saved = await apiRef.current.saveSettings(next)
    setSettings(saved)
    // 設定保存は OPC UA 公開へも反映されるため、状態を再取得する (#47)。
    await refreshOpcUa()
    setError(null)
    // 新しい revision を呼び出し側へ返す。フォームがこれを引き継がないと
    // 2 回目の保存で自分自身と衝突してしまう (#70)。
    return saved
  }, [refreshOpcUa])

  const resetSettings = useCallback(async () => {
    const next = await apiRef.current.resetSettings()
    setSettings(next)
    await refreshOpcUa()
    setError(null)
    return next
  }, [refreshOpcUa])

  const refresh = useCallback(async () => {
    try {
      const [list, st] = await Promise.all([apiRef.current.listSimulators(), apiRef.current.stats()])
      setServerSimsSync(() => list)
      setStats(st)
      setError(null)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e))
    }
  }, [setServerSimsSync])

  const value = useMemo<AppState>(
    () => ({
      ready,
      error,
      liveConnected,
      version,
      protocols,
      settings,
      opcua,
      sims,
      stats,
      statsHistory,
      logs,
      executions,
      watch,
      runningCount: sims.filter((s) => s.running).length,
      connectionCount: sims.reduce((a, s) => a + (s.running ? s.connections : 0), 0),
      startRow,
      stopRow,
      startAll,
      stopAll,
      addSimulator,
      updateRow,
      removeRow,
      resetProfiles,
      addWatch,
      updateWatch,
      removeWatch,
      refreshLogs,
      clearLogs,
      pushExecution,
      clearExecutions,
      saveSettings,
      resetSettings,
      refreshOpcUa,
      refresh,
    }),
    [
      ready,
      error,
      liveConnected,
      version,
      protocols,
      settings,
      opcua,
      sims,
      stats,
      statsHistory,
      logs,
      executions,
      watch,
      startRow,
      stopRow,
      startAll,
      stopAll,
      addSimulator,
      updateRow,
      removeRow,
      resetProfiles,
      addWatch,
      updateWatch,
      removeWatch,
      refreshLogs,
      clearLogs,
      pushExecution,
      clearExecutions,
      saveSettings,
      resetSettings,
      refreshOpcUa,
      refresh,
    ],
  )

  return <AppCtx.Provider value={value}>{children}</AppCtx.Provider>
}
