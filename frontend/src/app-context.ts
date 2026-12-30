import { createContext, useContext } from 'react'
import type { LogEntryDto, OpcUaStatusDto, ProtocolDto, RuntimeStatsDto, StartSimulatorRequest, UiSettingsDto } from './api/types'
import type { ByteOrderName, ReadFormat } from './format'

/**
 * サーバー側に保存するシミュレータ設定（プロファイル）(#71)。
 * 従来はブラウザの `localStorage`（`pls.profiles`）にしか無く、
 * ブラウザ変更や別マシンからのアクセスで失われていた。
 */
export interface SimProfile {
  /** クライアント発行の安定 ID */
  id: string
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
}

/**
 * デバイスモニタの監視エントリ 1 件 (#74)。
 * 書式・語数・語順はアドレス単位で持つ。従来は監視リスト全体に一律だったため、
 * `int` と `float` を同時に見られなかった。
 */
export interface WatchEntry {
  /** `D100` のような正規化済みアドレス */
  addr: string
  /**
   * 監視対象シミュレーターのサーバー側 ID（表示名ではない安定 ID）。
   * 未設定は空文字。行単位で持つため、複数シミュレーターを同時監視できる (#98)。
   */
  simulatorId: string
  format: ReadFormat
  /** 読み出す語数。`int` / `uint` / `float` は 2 が既定だが手動上書きできる */
  size: number
  /** 32bit 値の語順。シミュレータ内部はリトルエンディアン保存 */
  byteOrder: ByteOrderName
}

/** ダッシュボードの表に渡す 1 行 = プロファイル + 実行状態 */
export interface SimulatorRow extends SimProfile {
  /**
   * 起動中に紐づくサーバー側 ID。停止中や未紐付けは null。
   * 設定ではなく実行状態なので、`(protocol, series, tcp, udp)` から毎回導出する (#71)。
   */
  serverId: string | null
  running: boolean
  connections: number
  uptimeSec: number
  readOperations: number
  writeOperations: number
  /** プロファイル無しでサーバー側だけに起動しているインスタンス */
  orphan: boolean
}

/** CLI / HTTP / デバイス読み書き の実行履歴 1 件 (#62, #69)。 */
export interface ExecutionEntry {
  /** クライアント発行の一意 ID */
  id: string
  /** 実行経路 */
  kind: ExecutionKind
  /** 1 行で示す対象（`UnifiedDeviceSimulator.Console read ...` / `GET /api/...` / `D100`） */
  label: string
  /** 実行開始時刻（ISO） */
  startedAt: string
  /** 終了コード。HTTP は HTTP ステータス、読み書きは成否で 0 / 1、未取得は null */
  exitCode: number | null
  /** 成否の短い表示（`exit 0` / `200 OK` / 読み取り値 など） */
  statusText: string
  /** 成否 */
  ok: boolean
  /** 所要時間（ms） */
  elapsedMs: number
  /** 標準出力 / レスポンス本文 / 読み取り結果 */
  output: string
  /** 標準エラー / エラー本文 */
  errorText: string
  /** 引数・コマンドライン・リクエストボディなど、再実行に使える詳細 (#69)。 */
  detail?: string
}

/** 実行履歴に記録する経路 (#69)。 */
export type ExecutionKind = 'read' | 'write' | 'cli' | 'http'

export interface AppState {
  /** 初期ロード完了 */
  ready: boolean
  /** 直近の致命的エラー（null = 正常） */
  error: string | null
  /** SignalR 接続中 */
  liveConnected: boolean
  /** サーバーから取得したバージョン。未取得は null (#108) */
  version: string | null

  protocols: ProtocolDto[]
  settings: UiSettingsDto | null
  /** OPC UA 公開の状態。サーバーが非対応の場合は null (#47) */
  opcua: OpcUaStatusDto | null
  sims: SimulatorRow[]
  stats: RuntimeStatsDto
  /** スループットの時系列（SignalR の stats 配信から蓄積） */
  statsHistory: number[]
  logs: LogEntryDto[]

  /** CLI / HTTP 実行の履歴。新しい順。ブラウザには保存しない (#62)。 */
  executions: ExecutionEntry[]

  runningCount: number
  connectionCount: number

  startRow: (id: string) => Promise<void>
  stopRow: (id: string) => Promise<void>
  startAll: () => Promise<number>
  stopAll: () => Promise<number>
  addSimulator: (req: StartSimulatorRequest) => Promise<SimulatorRow>
  updateRow: (id: string, req: StartSimulatorRequest) => Promise<void>
  removeRow: (id: string) => Promise<void>
  /** 構成一覧をサーバー側の既定値へ戻す (#71)。保存済みの構成は失われる。 */
  resetProfiles: () => Promise<void>

  /** デバイスモニタの監視エントリ。ブラウザに保存し、クライアント画面からも共有する (#74) */
  watch: WatchEntry[]
  /** 監視エントリを追加する。同一 (simulatorId, addr) が既存なら false を返す。書式等を省略すると既定値 (#74, #98)。 */
  addWatch: (addr: string, simulatorId: string, format?: ReadFormat, size?: number, byteOrder?: ByteOrderName) => boolean
  /** 監視エントリの対象・書式・語数・語順を変更する。行のキーは (simulatorId, addr) (#74, #98)。 */
  updateWatch: (simulatorId: string, addr: string, patch: Partial<Omit<WatchEntry, 'addr'>>) => void
  removeWatch: (simulatorId: string, addr: string) => void

  refreshLogs: () => Promise<void>
  clearLogs: () => Promise<number>

  /** 実行履歴へ 1 件積む。ID と開始時刻はここで採番する (#62)。 */
  pushExecution: (entry: Omit<ExecutionEntry, 'id' | 'startedAt'>) => void
  /** 実行履歴を空にする (#62)。 */
  clearExecutions: () => void
  /** 設定を保存し、サーバーが返した新しい revision を含む設定を返す (#70)。 */
  saveSettings: (next: UiSettingsDto) => Promise<UiSettingsDto>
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
