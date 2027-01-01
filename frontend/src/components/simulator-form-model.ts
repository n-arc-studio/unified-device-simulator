import type { SeriesDto } from '../api/types'

/**
 * シミュレータ追加フォームの 3 軸分解（設備 / プロトコル / フォーマット）。
 *
 * カタログの `series` 名は三菱では設備・フォーマット・局を 1 本の enum 名に
 * 埋め込んでいる（例: `QJ71E71_Binary_Station1`）。そのまま出すと利用者が
 * どの軸を選んでいるのか読めないため、表示は「設備（フォーマット記号を除いた基底名）」
 * と「フォーマット（`SeriesDto.isBinary`）」に分け、送信時は元の series 名へ戻す。
 * 三菱以外はシリーズが 1 件でフォーマットは常にバイナリのため、設備＝シリーズ名、
 * フォーマット選択は 1 件（無効化表示）になる。
 */

/** series 名からフォーマット記号（`_Binary` / `_ASCII`）を取り除いた設備キー。 */
export function equipmentKey(seriesName: string): string {
  return seriesName.replace(/_(?:Binary|ASCII)(?=_|$)/, '')
}

/** 設備キー一覧。カタログの出現順を保ち重複を除く。 */
export function equipmentOptions(rows: SeriesDto[]): string[] {
  const seen = new Set<string>()
  const out: string[] = []
  for (const row of rows) {
    const key = equipmentKey(row.name)
    if (!seen.has(key)) {
      seen.add(key)
      out.push(key)
    }
  }
  return out
}

/** 指定設備で実際に存在するフォーマット（バイナリ優先）。 */
export function formatOptions(rows: SeriesDto[], equipment: string): boolean[] {
  const seen = new Set<boolean>()
  for (const row of rows) {
    if (equipmentKey(row.name) === equipment) seen.add(row.isBinary)
  }
  return [true, false].filter((v) => seen.has(v))
}

export function findSeriesRow(rows: SeriesDto[], equipment: string, isBinary: boolean): SeriesDto | undefined {
  return rows.find((row) => equipmentKey(row.name) === equipment && row.isBinary === isBinary)
}

const equipmentLabels: Record<string, string> = {
  QJ71E71_Station1: 'Q/L/iQ-R（QJ71E71）・アクセス局1',
  QJ71E71_Station2: 'Q/L/iQ-R（QJ71E71）・アクセス局2',
  QJ71E71_Station3: 'Q/L/iQ-R（QJ71E71）・アクセス局3',
  FX5U_CPU: 'iQ-F（FX5U）・CPUポート',
  AJ71QE71_Station1: 'QnA（AJ71QE71）・アクセス局1',
  AJ71QE71_Station2: 'QnA（AJ71QE71）・アクセス局2',
}

export function equipmentLabel(equipment: string): string {
  return equipmentLabels[equipment] ?? equipment
}
