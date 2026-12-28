import type { DeviceInfoDto, DynamicFormat, DynamicRuleDto, DynamicValueDto } from '../api/types'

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
    size: null,
    byteOrder: null,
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
    resolvedFormat: _resolvedFormat,
    resolvedSize: _resolvedSize,
    ...rule
  } = dto
  return rule
}

/** 書式ごとの自然な範囲・増分 (#75)。 */
const formatDefaults: Record<DynamicFormat, { min: number; max: number; step: number }> = {
  ushort: { min: 0, max: 65535, step: 1 },
  short: { min: -32768, max: 32767, step: 1 },
  int: { min: 0, max: 1_000_000, step: 1 },
  float: { min: 0, max: 1000, step: 0.5 },
  bool: { min: 0, max: 1, step: 1 },
}

function hasFraction(value: number | null | undefined): boolean {
  return value != null && Number.isFinite(value) && value !== Math.trunc(value)
}

/**
 * 書式未指定（「自動」）のときにサーバーが解決する書式を模倣する (#75)。
 * サーバー実装: `DynamicValueRule.InferFormat`。範囲設定に小数があれば float。
 */
export function resolveDynamicFormat(rule: DynamicRuleDto): DynamicFormat {
  if (rule.format) return rule.format as DynamicFormat
  const fractional =
    hasFraction(rule.step) || hasFraction(rule.min) || hasFraction(rule.max) || hasFraction(rule.initial) || rule.values.some(hasFraction)
  if (fractional) return 'float'
  return rule.min < 0 ? 'short' : 'ushort'
}

/**
 * 書式の選択に合わせて `min` / `max` / `step` をその型で意味のある値へ寄せる (#75)。
 * 範囲が新しい書式に収まらない場合のみ初期値へ置き換え、増分は常に型の整数・小数制約に合わせる。
 */
export function applyFormatDefaults(rule: DynamicRuleDto, format: DynamicFormat | null): DynamicRuleDto {
  if (!format) return { ...rule, format: null }

  const defaults = formatDefaults[format]
  const next: DynamicRuleDto = { ...rule, format }
  if (next.min < defaults.min || next.max > defaults.max) {
    next.min = defaults.min
    next.max = defaults.max
  }
  next.step = format === 'float' ? Math.max(next.step, defaults.step) : Math.max(1, Math.trunc(next.step))
  return next
}
