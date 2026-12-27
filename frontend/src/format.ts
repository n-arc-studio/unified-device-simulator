/** 秒数を "HH:MM:SS" に整形する。 */
export function formatUptime(sec: number): string {
  if (!Number.isFinite(sec) || sec < 0) return '-'
  const h = Math.floor(sec / 3600)
  const m = Math.floor((sec % 3600) / 60)
  const s = Math.floor(sec % 60)
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

/** ISO 文字列をロケール依存の時刻表示にする。 */
export function formatTime(iso: string, intl: Intl.LocalesArgument): string {
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return iso
  return d.toLocaleTimeString(intl, { hour12: false })
}

/** 数値を 3 桁区切りで表示する。 */
export function formatInt(n: number): string {
  return Math.round(n).toLocaleString('en-US')
}

export const readFormats = ['short', 'dec', 'hex', 'bin', 'float'] as const
export type ReadFormat = (typeof readFormats)[number]

/** ワード値を指定書式で表示する。ワード値が無い場合はバイト列の 16 進表現にフォールバックする。 */
export function formatWord(word: number | null, bytes: number[], fmt: ReadFormat): string {
  if (word === null) {
    if (bytes.length === 0) return '—'
    return bytes.map((b) => b.toString(16).padStart(2, '0')).join(' ')
  }
  switch (fmt) {
    case 'hex':
      return `0x${word.toString(16).toUpperCase().padStart(4, '0')}`
    case 'bin':
      return word.toString(2).padStart(16, '0')
    case 'float': {
      const view = new DataView(new ArrayBuffer(4))
      view.setUint16(0, word & 0xffff, true)
      view.setUint16(2, 0, true)
      return view.getFloat32(0, true).toFixed(4)
    }
    default:
      return String(word)
  }
}
