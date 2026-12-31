/**
 * バックエンド（UnifiedDeviceSimulator.Web / Hosting）が返す DTO の型定義。
 * src/UnifiedDeviceSimulator.Hosting/Models.cs・DeviceCatalog.cs・InMemoryLogSink.cs・
 * AppSettingsStore.cs・CliApiEndpoints.cs と 1:1 で対応させる。
 */

export type ProtocolId = 'mitsubishi' | 'omron' | 'keyence' | 'modbus'

/** GET /api/catalog/protocols */
export interface ProtocolDto {
  id: string
  displayName: string
  vendor: string
  description: string
  defaultPort: number
  simulatorAvailable: boolean
  transports: string[]
  series: string[]
}

/** GET /api/catalog/devices の 1 件 */
export interface DeviceInfoDto {
  type: string
  code: number
  name: string
  isWord: boolean
  /** 指定可能な最小アドレス。既定 0 (#138) */
  minAddress?: number | null
  /** 指定可能な最大アドレス。範囲を断定できないプロトコルは null（範囲不明）で、メモリマップは移動を止めない (#138) */
  maxAddress?: number | null
}

/** GET /api/catalog/series */
export interface SeriesDto {
  protocol: string
  name: string
  description: string
  defaultPort: number
  isBinary: boolean
  devices: DeviceInfoDto[]
}

/** POST /api/simulators の要求本文（SimulatorConfig） */
export interface StartSimulatorRequest {
  protocol: string
  series?: string | null
  tcp?: number | null
  udp?: number | null
  scenario?: string | null
  dynamics?: DynamicRuleDto[]
  /** 起動元となるダッシュボード構成の ID。指定すると構成に保存した値の自動変化ルールが起動時に注入される (#76) */
  profileId?: string | null
}

/**
 * GET /api/scenario-files の応答 (#101)。
 * `files` はサーバーの許可ディレクトリ（既定は起動時のカレントディレクトリ、`--path-root` で変更可）からの
 * 相対パスで、区切りは常に `/`。そのまま `scenario` に指定できる。
 * 基準ディレクトリの絶対パスは返さない（匿名で読めるため、サーバ側の配置を漏らさない）。
 */
export interface ScenarioFilesDto {
  /** 一覧を取得できた場合は true。`--allow-any-path` 運用では一覧を出さず false。 */
  listed: boolean
  /** 読み込めるシナリオ ファイルの相対パス。大文字小文字を区別せず辞書順。 */
  files: string[]
  /** 件数上限に達して打ち切った場合は true。このとき一覧は全件ではない。 */
  truncated: boolean
}

/**
 * 値の自動変化ルール（DynamicValueRule）。
 * シナリオの `dynamics` と `simulator.json` の `simulators[].dynamics` で共通 (#50)。
 */
export interface DynamicRuleDto {
  /** 一意 ID。省略時は `${type}${address}` */
  id?: string | null
  type: string
  address: number
  mode: DynamicMode
  intervalMs: number
  step: number
  min: number
  max: number
  wrap: boolean
  format?: string | null
  /** 確保するワード数。省略時は書式から自動決定（`int` / `float` は 2、それ以外 1）(#75) */
  size?: number | null
  /** 32bit 値を複数ワードへ展開する際の語順。既定は `little` (#75) */
  byteOrder?: string | null
  values: number[]
  periodMs: number
  initial?: number | null
  enabled: boolean
}

/** 値の自動変化モード (#50) */
export type DynamicMode = 'increment' | 'decrement' | 'random' | 'sine' | 'toggle' | 'sequence'

export const dynamicModes: DynamicMode[] = ['increment', 'decrement', 'random', 'sine', 'toggle', 'sequence']

/** 値の解釈書式 (#50) */
export type DynamicFormat = 'ushort' | 'short' | 'int' | 'float' | 'bool'

export const dynamicFormats: DynamicFormat[] = ['ushort', 'short', 'int', 'float', 'bool']

/** 32bit 値の語順 (#75) */
export type DynamicByteOrder = 'little' | 'big' | 'littleWordSwap' | 'bigWordSwap'

export const dynamicByteOrders: DynamicByteOrder[] = ['little', 'big', 'littleWordSwap', 'bigWordSwap']

/** その書式が自然に収まるワード数 (#75)。サーバーの `DynamicValueFormats.NaturalWordCount` に対応。 */
export function naturalWordCount(format?: string | null): number {
  return format === 'int' || format === 'float' ? 2 : 1
}

/** GET /api/dynamics の 1 件（DynamicValueDto）。設定値と実行状態を 1 行に並べた形 (#50)。 */
export interface DynamicValueDto extends DynamicRuleDto {
  /** 書式未指定（自動）ときにサーバーが解決した書式 (#75) */
  resolvedFormat: string
  /** 実際に確保されるワード数 (#75) */
  resolvedSize: number
  simulatorId: string
  lastValue: number | null
  lastAppliedAt: string | null
  appliedCount: number
}

/** 起動中シミュレータ（RunningSimulatorInfo） */
export interface SimulatorDto {
  id: string
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  running: boolean
  uptimeSec: number
  connections: number
  readOperations: number
  writeOperations: number
}

/**
 * GET/PUT /api/profiles の 1 件（SimulatorProfile）(#71)。
 * ブラウザの localStorage にあったシミュレータ構成をサーバー側へ移したもの。
 * 起動中の状態（`serverId` など）は設定ではないため含まない。
 */
export interface SimulatorProfileDto {
  /** クライアント発行の安定 ID */
  id: string
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  /** 一覧内の表示順。PUT では送らず、サーバーが並び順で採番し直す */
  position: number
}

/** GET /api/health（匿名で読める範囲。#87, #108） */
export interface HealthDto {
  status: 'healthy' | 'degraded'
  pathRestriction: 'restricted' | 'unrestricted'
  /** サーバーのアセンブリバージョン。Web GUI 右上の表記に使う (#108) */
  version: string
}

/** GET /api/stats */
export interface RuntimeStatsDto {
  systemOnline: boolean
  runningCount: number
  totalCount: number
  connections: number
  readOperations: number
  writeOperations: number
  throughputPerSec: number
  sampledAt: string
}

/** GET /api/logs の 1 件（LogEntryDto） */
export interface LogEntryDto {
  id: number
  timestamp: string
  level: 'Trace' | 'Debug' | 'Information' | 'Warning' | 'Error' | 'Critical'
  source: string
  message: string
  exception: string | null
}

/** GET/PUT /api/settings（UiSettings） */
export interface UiSettingsDto {
  autoRefresh: boolean
  refreshIntervalMs: number
  logBufferLimit: number
  restoreOnStartup: boolean
  restApiBaseUrl: string
  hubUrl: string
  logLevel: string
  enabledProtocols: string[]
  opcua: OpcUaSettingsDto
  /**
   * 楽観同時実行トークン (#70)。GET で受け取り、PUT でそのまま返すと、
   * 他ブラウザが先に保存していた場合は 409 になる。未指定なら常に上書き。
   */
  revision?: string | null
}

/**
 * OPC UA 公開の設定（OpcUaSettings）。
 * OPC UA はシミュレータではなく、起動中のシミュレータ全体を公開するレイヤ (#47)。
 */
export interface OpcUaSettingsDto {
  enabled: boolean
  port: number
  range: number
  /** 待ち受けアドレス。既定 localhost（実効値 127.0.0.1）(#86) */
  bindAddress: string
  /** OPC UA 経由の書き込みを許可するか。既定 false（読み取り専用）(#86) */
  writeAccess: boolean
  /** MessageSecurityMode.None を広告するか。既定 false（Basic256Sha256 のみ）(#86) */
  allowInsecure: boolean
  pkiRoot: string | null
}

/** GET/PUT /api/opcua（OpcUaStatusDto） */
export interface OpcUaStatusDto {
  enabled: boolean
  running: boolean
  endpointUrl: string
  port: number
  range: number
  /** 実際にバインドしているアドレス。未起動時は空文字 (#86) */
  bindAddress: string
  /** 書き込みを許可しているか (#86) */
  writeAccess: boolean
  /** MessageSecurityMode.None を広告しているか (#86) */
  allowInsecure: boolean
  published: string[]
  error: string | null
}

/** GET /api/devices/{id}/{type}/{address} */
export interface DeviceSnapshotDto {
  id: string
  type: string
  address: number
  size: number
  bytes: number[]
  word: number | null
  bit: boolean | null
}

/** PUT /api/devices/{id}/{type}/{address} の要求本文 */
export interface DeviceWriteBody {
  word?: number
  bit?: boolean
  bytes?: number[]
}

/** POST /api/devices/{id}/bulk-read の要求項目。`size` はワード数で、連続範囲（ウィンドウ）読みも表せる (#131) */
export interface DeviceReadRequest {
  type: string
  address: number
  size?: number
}

/** POST /api/devices/{id}/bulk-read の結果。items は要求と同じ順序・同じ件数 (#131) */
export interface DeviceBulkReadResult {
  items: DeviceSnapshotDto[]
}

/** POST /api/cli の要求本文 */
export interface CliRunRequestDto {
  command: string
  args: string[]
}

/** POST /api/cli の結果 */
export interface CliRunResultDto {
  command: string
  exitCode: number
  stdout: string
  stderr: string
  elapsedMs: number
}

/** GET /api/cli/commands */
export type CliCommandsDto = string[]

/** GET /api/auth/me と POST /api/auth/login の応答 (#72) */
export interface AuthUserDto {
  id: string
  userName: string
  roles: string[]
}

/** GET /api/users の 1 行 (#72) */
export interface UserDto {
  id: string
  userName: string
  roles: string[]
}

/** GET /api/audit の 1 件 (#72) */
export interface AuditEntryDto {
  id: number
  timestamp: string
  userId: string | null
  userName: string | null
  action: string
  target: string | null
  detail: string | null
  remoteIp: string | null
  success: boolean
}
