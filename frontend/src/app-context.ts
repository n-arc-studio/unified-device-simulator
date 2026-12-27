import { createContext, useContext } from 'react'
import type { LogEntryDto, OpcUaStatusDto, ProtocolDto, RuntimeStatsDto, StartSimulatorRequest, UiSettingsDto } from './api/types'

/** ローカルに保持するシミュレータ設定（プロファイル）。サーバー未起動でも一覧に残す。 */
export interface SimProfile {
  /** クライアント発行の安定 ID */
  id: string
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  scenario: string | null
  /** 起動中に紐づくサーバー側 ID。停止中は null */
  serverId: string | null
}

/** ダッシュボードの表に渡す 1 行 = プロファイル + 実行状態 */
export interface SimulatorRow extends SimProfile {
  running: boolean
  connections: number
  uptimeSec: number
  readOperations: number
  writeOperations: number
  /** プロファイル無しでサーバー側だけに起動しているインスタンス */
  orphan: boolean
}

export interface AppState {
  /** 初期ロード完了 */
  ready: boolean
  /** 直近の致命的エラー（null = 正常） */
  error: string | null
  /** SignalR 接続中 */
  liveConnected: boolean

  protocols: ProtocolDto[]
  settings: UiSettingsDto | null
  /** OPC UA 公開の状態。サーバーが非対応の場合は null (#47) */
  opcua: OpcUaStatusDto | null
  sims: SimulatorRow[]
  stats: RuntimeStatsDto
  /** スループットの時系列（SignalR の stats 配信から蓄積） */
  statsHistory: number[]
  logs: LogEntryDto[]

  runningCount: number
  connectionCount: number

  startRow: (id: string) => Promise<void>
  stopRow: (id: string) => Promise<void>
  startAll: () => Promise<number>
  stopAll: () => Promise<number>
  addSimulator: (req: StartSimulatorRequest) => Promise<SimulatorRow>
  updateRow: (id: string, req: StartSimulatorRequest) => Promise<void>
  removeRow: (id: string) => Promise<void>

  /** デバイスモニタの監視アドレス。ブラウザに保存し、クライアント画面からも共有する */
  watch: string[]
  /** 監視アドレスを追加する。既に監視済みの場合は false を返す。 */
  addWatch: (addr: string) => boolean
  removeWatch: (addr: string) => void

  refreshLogs: () => Promise<void>
  clearLogs: () => Promise<number>
  saveSettings: (next: UiSettingsDto) => Promise<void>
  resetSettings: () => Promise<UiSettingsDto>
  refreshOpcUa: () => Promise<void>
  refresh: () => Promise<void>
}

export const AppCtx = createContext<AppState | null>(null)

export function useAppState(): AppState {
  const ctx = useContext(AppCtx)
  if (!ctx) throw new Error('useAppState must be used within AppStateProvider')
  return ctx
}
