import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { AppCtx, type AppState, type ExecutionEntry, type SimProfile, type SimulatorRow } from './app-context'
import { ApiClient, ApiError, DEFAULT_API_BASE } from './api/client'
import { LiveConnection } from './api/live'
import type { LogEntryDto, RuntimeStatsDto, SimulatorDto, StartSimulatorRequest, UiSettingsDto } from './api/types'

const PROFILES_KEY = 'pls.profiles'
const WATCH_KEY = 'pls.watch'
const HISTORY_LEN = 40
const EXECUTION_LEN = 200
const OUTPUT_LEN = 10_000

const defaultWatch = ['D100', 'D101', 'M0', 'M1']

function loadWatch(): string[] {
  try {
    const raw = localStorage.getItem(WATCH_KEY)
    if (!raw) return defaultWatch
    const parsed = JSON.parse(raw) as string[]
    return Array.isArray(parsed) ? parsed : defaultWatch
  } catch {
    return defaultWatch
  }
}

function saveWatch(list: string[]): void {
  try {
    localStorage.setItem(WATCH_KEY, JSON.stringify(list))
  } catch {
    // ストレージエラー（プライベートモード等）は無視
  }
}

const defaultProfiles: SimProfile[] = [
  {
    id: 'p-mitsubishi',
    protocol: 'mitsubishi',
    series: 'QJ71E71_Binary_Station1',
    tcp: 5000,
    udp: null,
    serverId: null,
  },
  { id: 'p-omron', protocol: 'omron', series: null, tcp: 9600, udp: 9600, serverId: null },
]

function loadProfiles(): SimProfile[] {
  try {
    const raw = localStorage.getItem(PROFILES_KEY)
    if (!raw) return defaultProfiles
    const parsed = JSON.parse(raw) as SimProfile[]
    return Array.isArray(parsed) && parsed.length > 0 ? parsed : defaultProfiles
  } catch {
    return defaultProfiles
  }
}

function saveProfiles(profiles: SimProfile[]): void {
  try {
    localStorage.setItem(PROFILES_KEY, JSON.stringify(profiles))
  } catch {
    // ストレージエラー（プライベートモード等）は無視
  }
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

  const [protocols, setProtocols] = useState<AppState['protocols']>([])
  const [settings, setSettings] = useState<AppState['settings']>(null)
  const [opcua, setOpcua] = useState<AppState['opcua']>(null)
  const [profiles, setProfiles] = useState<SimProfile[]>(loadProfiles)
  const [watch, setWatch] = useState<string[]>(loadWatch)
  const [serverSims, setServerSims] = useState<SimulatorDto[]>([])
  const [stats, setStats] = useState<RuntimeStatsDto>(emptyStats)
  const [statsHistory, setStatsHistory] = useState<number[]>([])
  const [logs, setLogs] = useState<LogEntryDto[]>([])
  const [executions, setExecutions] = useState<ExecutionEntry[]>([])

  const apiRef = useRef(new ApiClient(DEFAULT_API_BASE))
  const profilesRef = useRef(profiles)
  const serverSimsRef = useRef(serverSims)

  // ref を state より先に同期する。effect 待ちだと、起動直後の連続操作が
  // 「まだ起動していない」判定になり、同じエンドポイントへ多重起動する。
  const setProfilesSync = useCallback((updater: (prev: SimProfile[]) => SimProfile[]) => {
    const next = updater(profilesRef.current)
    profilesRef.current = next
    saveProfiles(next)
    setProfiles(next)
  }, [])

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

  /** サーバー側 ID をプロファイルへ反映する。 */
  const attachServerId = useCallback(
    (profileId: string, serverId: string | null) => {
      setProfilesSync((prev) => prev.map((p) => (p.id === profileId ? { ...p, serverId } : p)))
    },
    [setProfilesSync],
  )

  // --- 初期ロード -------------------------------------------------------
  useEffect(() => {
    let cancelled = false
    const a = apiRef.current

    async function init() {
      try {
        const [protos, sims, st, logList, cfg, ua] = await Promise.all([
          a.protocols(),
          a.listSimulators(),
          a.stats(),
          a.logs({ take: 500 }),
          a.getSettings().catch(() => null),
          a.getOpcUa().catch(() => null),
        ])
        if (cancelled) return
        setProtocols(protos)
        setServerSimsSync(() => sims)
        setStats(st)
        setLogs(logList)
        setSettings(cfg)
        setOpcua(ua)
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
  const sims = useMemo<SimulatorRow[]>(() => {
    const byServerId = new Map(serverSims.map((s) => [s.id, s]))
    const claimed = new Set<string>()

    const rows: SimulatorRow[] = profiles.map((p) => {
      const live = p.serverId ? byServerId.get(p.serverId) : undefined
      if (live) claimed.add(live.id)
      return {
        ...p,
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
  }, [profiles, serverSims])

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

      const live = row.serverId ? serverSimsRef.current.find((s) => s.id === row.serverId) : undefined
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
        })
        attachServerId(id, created.id)
        setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
        setError(null)
      } finally {
        startingRef.current.delete(id)
      }
    },
    [attachServerId, setServerSimsSync],
  )

  const stopRow = useCallback(
    async (id: string) => {
      const row = profilesRef.current.find((p) => p.id === id)
      const serverId = row?.serverId ?? id
      await apiRef.current.stopSimulator(serverId)
      if (row) attachServerId(id, null)
      setServerSimsSync((prev) => prev.filter((s) => s.id !== serverId))
      setError(null)
    },
    [attachServerId, setServerSimsSync],
  )

  const startAll = useCallback(async () => {
    let n = 0
    for (const p of profilesRef.current) {
      const live = p.serverId ? serverSimsRef.current.find((s) => s.id === p.serverId) : undefined
      if (live?.running) continue
      try {
        await startRow(p.id)
        n++
      } catch (e) {
        setError(e instanceof ApiError ? e.message : String(e))
      }
    }
    return n
  }, [startRow])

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
    setProfilesSync((prev) => prev.map((p) => (p.serverId ? { ...p, serverId: null } : p)))
    return n
  }, [setProfilesSync, setServerSimsSync])

  const addSimulator = useCallback(
    async (req: StartSimulatorRequest) => {
      const created = await apiRef.current.startSimulator(req)
      const profile: SimProfile = {
        id: `p-${Date.now().toString(36)}`,
        protocol: req.protocol,
        series: req.series ?? null,
        tcp: req.tcp ?? null,
        udp: req.udp ?? null,
        serverId: created.id,
      }
      setProfilesSync((prev) => [...prev, profile])
      setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
      setError(null)
      return {
        ...profile,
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
      const serverId = profile?.serverId ?? id
      if (serverSimsRef.current.some((s) => s.id === serverId)) {
        await apiRef.current.stopSimulator(serverId).catch(() => undefined)
        setServerSimsSync((prev) => prev.filter((s) => s.id !== serverId))
      }
      if (profile) setProfilesSync((prev) => prev.filter((p) => p.id !== id))
    },
    [setProfilesSync, setServerSimsSync],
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
        const live = profile.serverId
          ? serverSimsRef.current.find((s) => s.id === profile.serverId)
          : undefined

        // 停止中なら設定の保存だけ。起動中なら新しい設定でインスタンスを作り直す。
        if (!live) {
          setProfilesSync((prev) => prev.map((p) => (p.id === id ? next : p)))
          setError(null)
          return
        }

        await apiRef.current.stopSimulator(live.id).catch(() => undefined)
        setServerSimsSync((prev) => prev.filter((s) => s.id !== live.id))
        setProfilesSync((prev) => prev.map((p) => (p.id === id ? { ...next, serverId: null } : p)))

        const created = await apiRef.current.startSimulator(req)
        attachServerId(id, created.id)
        setServerSimsSync((prev) => [...prev.filter((s) => s.id !== created.id), created])
        setError(null)
      } finally {
        startingRef.current.delete(id)
      }
    },
    [attachServerId, setProfilesSync, setServerSimsSync],
  )

  // --- デバイスモニタの監視アドレス --------------------------------------
  // クライアント画面の「監視に追加」とダッシュボードのモニタが同じ一覧を使う。
  const watchRef = useRef(watch)
  const setWatchSync = useCallback((updater: (prev: string[]) => string[]) => {
    const next = updater(watchRef.current)
    watchRef.current = next
    saveWatch(next)
    setWatch(next)
  }, [])

  const addWatch = useCallback(
    (addr: string) => {
      const normalized = addr.trim().toUpperCase()
      if (normalized === '' || watchRef.current.includes(normalized)) return false
      setWatchSync((prev) => [normalized, ...prev])
      return true
    },
    [setWatchSync],
  )

  const removeWatch = useCallback(
    (addr: string) => setWatchSync((prev) => prev.filter((x) => x !== addr)),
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
      addWatch,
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
      addWatch,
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
