import type { DeviceInfoDto, DynamicRuleDto, DynamicValueDto } from '../api/types'

/** プロトコルごとに無難な初期デバイス種別（カタログが取れない場合の最終フォールバック）。 */
export function defaultDeviceType(protocol: string): string {
  switch (protocol.toLowerCase()) {
    case 'omron':
      return 'W'
    case 'keyence':
      return 'M'
    case 'modbus':
      return '4X'
    default:
      return 'D'
  }
}

/**
 * 新規ルールの初期デバイス種別を選ぶ。
 * カタログが取れる場合は、既定種別が実在すればそれを、無ければ 16 ビット種の最後を、
 * それも無ければ一覧の最後の種別を使う（Modbus の `D` のような存在しない種別を避けるため）。
 */
export function pickDefaultDeviceType(protocol: string, deviceTypes?: DeviceInfoDto[] | null): string {
  const fallback = defaultDeviceType(protocol)
  if (!deviceTypes || deviceTypes.length === 0) return fallback
  if (deviceTypes.some((d) => d.type.toUpperCase() === fallback.toUpperCase())) return fallback
  const words = deviceTypes.filter((d) => d.isWord)
  const list = words.length > 0 ? words : deviceTypes
  return list[list.length - 1].type
}

/** 新規ルール既定値。インクリメント 1 刻み / 1 秒ごと。 */
export function newDynamicRule(type = 'D', address = 100): DynamicRuleDto {
  return {
    id: null,
    type: type.toUpperCase(),
    address,
    mode: 'increment',
    intervalMs: 1000,
    step: 1,
    min: 0,
    max: 9999,
    wrap: true,
    format: null,
    values: [],
    periodMs: 10000,
    initial: null,
    enabled: true,
  }
}

/** サーバーから返った DTO を編集用の平坦なルールへ落とす。 */
export function toRule(dto: DynamicValueDto): DynamicRuleDto {
  const {
    simulatorId: _simulatorId,
    lastValue: _lastValue,
    lastAppliedAt: _lastAppliedAt,
    appliedCount: _appliedCount,
    ...rule
  } = dto
  return rule
}
