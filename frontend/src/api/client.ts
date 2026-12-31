import type {
  AuditEntryDto,
  AuthUserDto,
  CliCommandsDto,
  CliRunRequestDto,
  CliRunResultDto,
  DeviceBulkReadResult,
  DeviceInfoDto,
  DeviceReadRequest,
  DeviceSnapshotDto,
  DeviceWriteBody,
  HealthDto,
  DynamicRuleDto,
  DynamicValueDto,
  LogEntryDto,
  OpcUaSettingsDto,
  OpcUaStatusDto,
  ProtocolDto,
  RuntimeStatsDto,
  ScenarioFilesDto,
  SeriesDto,
  SimulatorDto,
  SimulatorProfileDto,
  StartSimulatorRequest,
  UiSettingsDto,
  UserDto,
} from './types'

/** API 到達不能などのエラー。UI 側でメッセージ表示に使う。 */
export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status = 0) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

/** 開発時は Vite プロキシ経由（相対 /api）、本番は同一オリジンの /api。 */
export const DEFAULT_API_BASE = '/api'

/**
 * /api 配下の REST クライアント。
 * 戻り値の型はすべて `./types` の DTO に固定し、ページ側で再変換しない。
 */
export class ApiClient {
  private readonly base: string

  constructor(base: string = DEFAULT_API_BASE) {
    this.base = base.replace(/\/+$/, '')
  }

  /** 相対 URL を解決する。 */
  url(path: string): string {
    return `${this.base}${path.startsWith('/') ? path : `/${path}`}`
  }

  private async request<T>(path: string, init?: RequestInit): Promise<T> {
    let res: Response
    try {
      res = await fetch(this.url(path), {
        ...init,
        headers: { Accept: 'application/json', ...(init?.body ? { 'Content-Type': 'application/json' } : {}) },
      })
    } catch (e) {
      throw new ApiError(e instanceof Error ? e.message : String(e))
    }

    if (res.status === 401) {
      // セッション切れ (#72)。AuthProvider が購読してログイン画面へ戻す。
      window.dispatchEvent(new Event('uds-unauthorized'))
    }

    if (!res.ok) {
      throw new ApiError(await this.readErrorMessage(res), res.status)
    }

    if (res.status === 204) return undefined as T
    return (await res.json()) as T
  }

  private async readErrorMessage(res: Response): Promise<string> {
    try {
      const text = await res.text()
      if (!text) return `${res.status} ${res.statusText}`
      try {
        const parsed = JSON.parse(text) as { error?: string }
        return parsed.error ?? text
      } catch {
        return text
      }
    } catch {
      return `${res.status} ${res.statusText}`
    }
  }

  // --- ヘルスチェック ---------------------------------------------------

  /** 稼働状態とサーバーのバージョン (#108)。匿名で読める。 */
  health(): Promise<HealthDto> {
    return this.request<HealthDto>('/health')
  }

  // --- カタログ ---------------------------------------------------------

  /** 対応プロトコル一覧 */
  protocols(): Promise<ProtocolDto[]> {
    return this.request<ProtocolDto[]>('/catalog/protocols')
  }

  /** プロトコルのシリーズ一覧（三菱のみ複数、他は 1 件） */
  series(protocol: string): Promise<SeriesDto[]> {
    return this.request<SeriesDto[]>(`/catalog/series?protocol=${encodeURIComponent(protocol)}`)
  }

  /** プロトコル（+ シリーズ）が扱うデバイス種別一覧 */
  devices(protocol: string, series?: string): Promise<DeviceInfoDto[]> {
    const q = new URLSearchParams({ protocol })
    if (series) q.set('series', series)
    return this.request<DeviceInfoDto[]>(`/catalog/devices?${q.toString()}`)
  }

  // --- シミュレータ -----------------------------------------------------

  listSimulators(): Promise<SimulatorDto[]> {
    return this.request<SimulatorDto[]>('/simulators')
  }

  startSimulator(body: StartSimulatorRequest): Promise<SimulatorDto> {
    return this.request<SimulatorDto>('/simulators', { method: 'POST', body: JSON.stringify(body) })
  }

  stopSimulator(id: string): Promise<void> {
    return this.request<void>(`/simulators/${encodeURIComponent(id)}`, { method: 'DELETE' })
  }

  // --- シミュレータ構成 (#71) --------------------------------------------

  /** 保存済みの構成一覧（表示順） */
  getProfiles(): Promise<SimulatorProfileDto[]> {
    return this.request<SimulatorProfileDto[]>('/profiles')
  }

  /** 構成一覧ごと置換する。`PUT /api/dynamics/{id}` と同じ置換セマンティクス。 */
  saveProfiles(body: SimulatorProfileDto[]): Promise<SimulatorProfileDto[]> {
    return this.request<SimulatorProfileDto[]>('/profiles', { method: 'PUT', body: JSON.stringify(body) })
  }

  /** 構成一覧を既定値へ戻す。 */
  resetProfiles(): Promise<SimulatorProfileDto[]> {
    return this.request<SimulatorProfileDto[]>('/profiles/reset', { method: 'POST' })
  }

  // --- 構成に保存した値の自動変化ルール (#76) -----------------------------
  // 起動中インスタンス向けの `/api/dynamics/*` と違い、シミュレータが停止していても使える。

  /** 構成に保存されたルール一覧。構成が見つからなければ 404。 */
  getProfileDynamics(profileId: string): Promise<DynamicRuleDto[]> {
    return this.request<DynamicRuleDto[]>(`/profiles/${encodeURIComponent(profileId)}/dynamics`)
  }

  /** 構成のルールを一覧ごと置換する。空配列で全削除と同じ。 */
  replaceProfileDynamics(profileId: string, rules: DynamicRuleDto[]): Promise<DynamicRuleDto[]> {
    return this.request<DynamicRuleDto[]>(`/profiles/${encodeURIComponent(profileId)}/dynamics`, {
      method: 'PUT',
      body: JSON.stringify(rules),
    })
  }

  /** 保存済みルールの有効 / 無効を切り替える。 */
  setProfileDynamicEnabled(profileId: string, ruleId: string, enabled: boolean): Promise<void> {
    return this.request<void>(
      `/profiles/${encodeURIComponent(profileId)}/dynamics/${encodeURIComponent(ruleId)}`,
      { method: 'PATCH', body: JSON.stringify({ enabled }) },
    )
  }

  /** 保存済みルールを 1 件削除する。 */
  removeProfileDynamic(profileId: string, ruleId: string): Promise<void> {
    return this.request<void>(
      `/profiles/${encodeURIComponent(profileId)}/dynamics/${encodeURIComponent(ruleId)}`,
      { method: 'DELETE' },
    )
  }

  // --- デバイス値 -------------------------------------------------------

  readDevice(id: string, type: string, address: number, size = 1): Promise<DeviceSnapshotDto> {
    return this.request<DeviceSnapshotDto>(
      `/devices/${encodeURIComponent(id)}/${encodeURIComponent(type)}/${address}?size=${size}`,
    )
  }

  /**
   * 複数の読み取り範囲を 1 往復で読む (#131)。
   * 監視ポーリング（アドレス単位）とメモリマップのウィンドウ読み（#138）で共用する。
   * 戻り値の `items` は要求と同じ順序・同じ件数。`signal` で取り消せる。
   */
  bulkRead(id: string, items: DeviceReadRequest[], signal?: AbortSignal): Promise<DeviceBulkReadResult> {
    return this.request<DeviceBulkReadResult>(`/devices/${encodeURIComponent(id)}/bulk-read`, {
      method: 'POST',
      body: JSON.stringify({ items }),
      signal,
    })
  }

  writeDevice(id: string, type: string, address: number, body: DeviceWriteBody, size = 1): Promise<DeviceSnapshotDto> {
    return this.request<DeviceSnapshotDto>(
      `/devices/${encodeURIComponent(id)}/${encodeURIComponent(type)}/${address}?size=${size}`,
      { method: 'PUT', body: JSON.stringify(body) },
    )
  }

  // --- 値の自動変化（ダイナミクス） (#50) --------------------------------

  /** 登録済みルール一覧。simulatorId を省略すると全シミュレータ分を返す。 */
  listDynamics(simulatorId?: string): Promise<DynamicValueDto[]> {
    const q = simulatorId ? `?simulatorId=${encodeURIComponent(simulatorId)}` : ''
    return this.request<DynamicValueDto[]>(`/dynamics${q}`)
  }

  /** ルールをまとめて置換する。空配列で全削除と同じ。 */
  replaceDynamics(simulatorId: string, rules: DynamicRuleDto[]): Promise<DynamicValueDto[]> {
    return this.request<DynamicValueDto[]>(`/dynamics/${encodeURIComponent(simulatorId)}`, {
      method: 'PUT',
      body: JSON.stringify(rules),
    })
  }

  /** ルールの有効 / 無効を切り替える。 */
  setDynamicEnabled(simulatorId: string, ruleId: string, enabled: boolean): Promise<DynamicValueDto> {
    return this.request<DynamicValueDto>(`/dynamics/${encodeURIComponent(simulatorId)}/${encodeURIComponent(ruleId)}`, {
      method: 'PATCH',
      body: JSON.stringify({ enabled }),
    })
  }

  /** ルールを 1 件削除する。 */
  removeDynamic(simulatorId: string, ruleId: string): Promise<void> {
    return this.request<void>(`/dynamics/${encodeURIComponent(simulatorId)}/${encodeURIComponent(ruleId)}`, {
      method: 'DELETE',
    })
  }

  /** 全ルールを削除する。 */
  clearDynamics(simulatorId: string): Promise<{ simulatorId: string; cleared: number }> {
    return this.request<{ simulatorId: string; cleared: number }>(`/dynamics/${encodeURIComponent(simulatorId)}`, {
      method: 'DELETE',
    })
  }

  // --- シナリオ ---------------------------------------------------------

  /**
   * サーバーが読み込めるシナリオ ファイルの一覧 (#101)。
   * 許可ディレクトリ（既定は起動時のカレントディレクトリ）配下に限定される。
   */
  scenarioFiles(): Promise<ScenarioFilesDto> {
    return this.request<ScenarioFilesDto>('/scenario-files')
  }

  // --- 統計 / ログ ------------------------------------------------------

  stats(): Promise<RuntimeStatsDto> {
    return this.request<RuntimeStatsDto>('/stats')
  }

  logs(query: { level?: string; source?: string; text?: string; after?: number; take?: number } = {}): Promise<LogEntryDto[]> {
    const q = new URLSearchParams()
    if (query.level) q.set('level', query.level)
    if (query.source) q.set('source', query.source)
    if (query.text) q.set('text', query.text)
    if (query.after !== undefined) q.set('after', String(query.after))
    if (query.take !== undefined) q.set('take', String(query.take))
    const s = q.toString()
    return this.request<LogEntryDto[]>(`/logs${s ? `?${s}` : ''}`)
  }

  clearLogs(): Promise<{ cleared: number }> {
    return this.request<{ cleared: number }>('/logs', { method: 'DELETE' })
  }

  // --- 設定 -------------------------------------------------------------

  getSettings(): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings')
  }

  saveSettings(body: UiSettingsDto): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings', { method: 'PUT', body: JSON.stringify(body) })
  }

  resetSettings(): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings/reset', { method: 'POST' })
  }

  // --- OPC UA 公開 ------------------------------------------------------

  getOpcUa(): Promise<OpcUaStatusDto> {
    return this.request<OpcUaStatusDto>('/opcua')
  }

  updateOpcUa(body: OpcUaSettingsDto): Promise<OpcUaStatusDto> {
    return this.request<OpcUaStatusDto>('/opcua', { method: 'PUT', body: JSON.stringify(body) })
  }

  // --- CLI ブリッジ -----------------------------------------------------

  cliCommands(): Promise<CliCommandsDto> {
    return this.request<CliCommandsDto>('/cli/commands')
  }

  runCli(body: CliRunRequestDto): Promise<CliRunResultDto> {
    return this.request<CliRunResultDto>('/cli', { method: 'POST', body: JSON.stringify(body) })
  }

  // --- 認証 / ユーザー管理 / 監査 (#72) ---------------------------------

  /** 現在のユーザー。未認証は 401 → ApiError。 */
  me(): Promise<AuthUserDto> {
    return this.request<AuthUserDto>('/auth/me')
  }

  login(userName: string, password: string): Promise<AuthUserDto> {
    return this.request<AuthUserDto>('/auth/login', { method: 'POST', body: JSON.stringify({ userName, password }) })
  }

  logout(): Promise<void> {
    return this.request<void>('/auth/logout', { method: 'POST' })
  }

  changePassword(currentPassword: string, newPassword: string): Promise<void> {
    return this.request<void>('/auth/password', {
      method: 'PUT',
      body: JSON.stringify({ currentPassword, newPassword }),
    })
  }

  /** ユーザー一覧（admin）。viewer/operator は 403。 */
  users(): Promise<UserDto[]> {
    return this.request<UserDto[]>('/users')
  }

  createUser(body: { userName: string; password: string; roles: string[] }): Promise<UserDto> {
    return this.request<UserDto>('/users', { method: 'POST', body: JSON.stringify(body) })
  }

  replaceUserRoles(id: string, roles: string[]): Promise<UserDto> {
    return this.request<UserDto>(`/users/${encodeURIComponent(id)}/roles`, { method: 'PUT', body: JSON.stringify({ roles }) })
  }

  resetUserPassword(id: string, password: string): Promise<void> {
    return this.request<void>(`/users/${encodeURIComponent(id)}/password`, { method: 'PUT', body: JSON.stringify({ password }) })
  }

  deleteUser(id: string): Promise<void> {
    return this.request<void>(`/users/${encodeURIComponent(id)}`, { method: 'DELETE' })
  }

  /** 監査ログ（新しい順）。 */
  audit(query: { take?: number; user?: string; action?: string } = {}): Promise<AuditEntryDto[]> {
    const q = new URLSearchParams()
    q.set('take', String(query.take ?? 300))
    if (query.user) q.set('user', query.user)
    if (query.action) q.set('action', query.action)
    return this.request<AuditEntryDto[]>(`/audit?${q.toString()}`)
  }
}

/** デフォルトのシングルトン。 */
export const api = new ApiClient()
