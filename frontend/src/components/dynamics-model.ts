import type { DynamicRuleDto, DynamicValueDto } from '../api/types'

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
