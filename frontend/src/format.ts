import type { TKey } from './i18n/dict'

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

/**
 * 読み込みフォーマット (#74)。
 * `int` / `uint` / `float` は 2 ワード、それ以外は 1 ワードを前提とする。
 */
export const readFormats = ['ushort', 'short', 'int', 'uint', 'float', 'hex', 'bin', 'bool'] as const
export type ReadFormat = (typeof readFormats)[number]

/** 32bit 値の語順。`UnifiedDeviceSimulator.Core.ByteOrder` に対応する (#74)。 */
export const byteOrders = ['little', 'big', 'littleWordSwap', 'bigWordSwap'] as const
export type ByteOrderName = (typeof byteOrders)[number]

/**
 * ワード順の表示ラベルの i18n キー (#96)。
 * `<option>` の `value` と保存値・API 値は英字のまま、表示だけロケールに寄せる。
 * `api/types.ts` の `DynamicByteOrder` も同じ 4 値なので、こちらでも引ける。
 */
export const byteOrderLabelKeys: Record<ByteOrderName, TKey> = {
  little: 'byteOrder.little',
  big: 'byteOrder.big',
  littleWordSwap: 'byteOrder.littleWordSwap',
  bigWordSwap: 'byteOrder.bigWordSwap',
}

/** 書式から自動決定される語数（`int` / `uint` / `float` は 2 ワード）(#74)。 */
export function defaultSizeFor(format: ReadFormat): number {
  return format === 'int' || format === 'uint' || format === 'float' ? 2 : 1
}

/** 書式と語数が要求するバイト数。`bool` は 1 バイトで足りる (#74)。 */
export function requiredBytes(format: ReadFormat, size: number): number {
  return format === 'bool' ? 1 : Math.max(1, size) * 2
}

/** 読み取り結果の状態。`short` は「未設定」ではなくデータ不足を示す (#74)。 */
export type ReadState = 'ok' | 'unset' | 'short'

export interface ReadInterpretation {
  /** 表示文字列。`state` が `ok` 以外では空。 */
  text: string
  /** 推移グラフに積む整形前の数値。解釈できない場合は null。 */
  value: number | null
  state: ReadState
}

/**
 * 語順付きのバイト列をリトルエンディアン表記へ正規化する。
 * 3 通りはいずれも自己逆写像なので、`ByteOrderConverter.Apply` と同じ操作になる (#74)。
 */
function normalizeOrder(bytes: Uint8Array, order: ByteOrderName): Uint8Array {
  const out = Uint8Array.from(bytes)
  switch (order) {
    case 'big':
      out.reverse()
      break
    case 'littleWordSwap':
      for (let i = 0; i + 1 < out.length; i += 2) {
        const t = out[i]
        out[i] = out[i + 1]
        out[i + 1] = t
      }
      break
    case 'bigWordSwap': {
      const words = Math.floor(out.length / 2)
      for (let w = 0; w < Math.floor(words / 2); w++) {
        const a = w * 2
        const b = (words - 1 - w) * 2
        for (let k = 0; k < 2; k++) {
          const t = out[a + k]
          out[a + k] = out[b + k]
          out[b + k] = t
        }
      }
      break
    }
  }
  return out
}

/** 正規化済みバイト列を符号なし整数として読む（推移グラフ用の数値）。 */
function unsignedValue(view: DataView): number {
  const len = view.byteLength
  if (len <= 2) return view.getUint16(0, true)
  if (len <= 4) return view.getUint32(0, true)
  let v = 0
  for (let i = 0; i < len; i++) v += view.getUint8(i) * 2 ** (8 * i)
  return v
}

/** 高位バイトから 16 進 2 桁（大文字）を並べる。 */
function toHex(data: Uint8Array): string {
  let s = '0x'
  for (let i = data.length - 1; i >= 0; i--) s += data[i].toString(16).toUpperCase().padStart(2, '0')
  return s
}

/** 高位語から 8 ビット列を並べる。語はスペースで区切る（1 ワード時は従来と同じ 16 桁）。 */
function toBinary(data: Uint8Array): string {
  const words: string[] = []
  for (let i = data.length - 2; i >= 0; i -= 2) {
    words.push(((data[i + 1] << 8) | data[i]).toString(2).padStart(16, '0'))
  }
  if (data.length % 2 === 1) words.push(data[data.length - 1].toString(2).padStart(8, '0'))
  return words.join(' ')
}

/**
 * API が返すバイト列を、書式・語数・語順に従って解釈する (#74)。
 * `word`（先頭 16bit）に依存しないため、D100/D101 にまたがる 32bit 浮動小数も正しく表示できる。
 */
export function interpretBytes(
  bytes: number[],
  format: ReadFormat,
  size = 1,
  order: ByteOrderName = 'little',
): ReadInterpretation {
  const need = requiredBytes(format, size)
  if (bytes.length === 0) return { text: '', value: null, state: 'unset' }
  if (bytes.length < need) return { text: '', value: null, state: 'short' }

  const src = Uint8Array.from(bytes.slice(0, need))
  const data = order === 'little' ? src : normalizeOrder(src, order)
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength)

  switch (format) {
    case 'bool': {
      const v = data[0] !== 0
      return { text: v ? 'true' : 'false', value: v ? 1 : 0, state: 'ok' }
    }
    case 'ushort': {
      const v = view.getUint16(0, true)
      return { text: String(v), value: v, state: 'ok' }
    }
    case 'short': {
      const v = view.getInt16(0, true)
      return { text: String(v), value: v, state: 'ok' }
    }
    case 'int': {
      const v = view.getInt32(0, true)
      return { text: String(v), value: v, state: 'ok' }
    }
    case 'uint': {
      const v = view.getUint32(0, true)
      return { text: String(v), value: v, state: 'ok' }
    }
    case 'float': {
      const v = view.getFloat32(0, true)
      return {
        text: Number.isFinite(v) ? v.toFixed(4) : String(v),
        value: Number.isFinite(v) ? v : null,
        state: 'ok',
      }
    }
    case 'hex':
      return { text: toHex(data), value: unsignedValue(view), state: 'ok' }
    case 'bin':
      return { text: toBinary(data), value: unsignedValue(view), state: 'ok' }
  }
}

/** `interpretBytes` の表示文字列だけを返す。未設定は `—`、不足は `取得バイト数/必要バイト数B` (#74)。 */
export function formatBytes(bytes: number[], format: ReadFormat, size = 1, order: ByteOrderName = 'little'): string {
  const r = interpretBytes(bytes, format, size, order)
  if (r.state === 'unset') return '—'
  if (r.state === 'short') return `${bytes.length}/${requiredBytes(format, size)}B`
  return r.text
}

/**
 * 書き込み値のエンコード結果 (#134)。
 * 不正な値は `key` 表示用の辞書キーと補間値を返す。送出を止めるかは呼び出し側の責任。
 */
export type WriteEncoding =
  | { ok: true; bytes: number[] }
  | { ok: false; key: TKey; params?: Record<string, string | number> }

/** 数値書式が受け付ける範囲。`float` は単精度で有限に収まること (#134)。 */
const writeRanges: Partial<Record<ReadFormat, readonly [number, number]>> = {
  ushort: [0, 0xffff],
  short: [-0x8000, 0x7fff],
  int: [-0x80000000, 0x7fffffff],
  uint: [0, 0xffffffff],
}

/**
 * 16 進 / 2 進リテラルを 2 進桁列（上位桁先頭）に正規化する (#134)。
 * `0x` / `0b` 接頭辞と、読み取り表示由来の空白を受け入れる。不正なら null。
 */
function toBinaryDigits(text: string, format: 'hex' | 'bin'): string | null {
  let s = text.replace(/\s+/g, '')
  if (format === 'hex') {
    if (/^0x/i.test(s)) s = s.slice(2)
    if (!/^[0-9a-fA-F]+$/.test(s)) return null
    // 1 桁 = 4 ビットへ展開し、8 桁（1 バイト）単位に切り揃える
    return s.replace(/./g, (c) => parseInt(c, 16).toString(2).padStart(4, '0'))
  }
  if (/^0b/i.test(s)) s = s.slice(2)
  return /^[01]+$/.test(s) ? s : null
}

/**
 * 書き込み値を、書式 × ワード数 × 語順に沿ったバイト列（メモリ配置そのまま）へ変換する (#134)。
 * {@link interpretBytes} の逆写像であり、送出前の妥当性チェックもここが担う。
 * 旧実装は常に 1 ワード整数化していたため float / 32bit 値が書けず、非数値は 0 を書いていた。
 */
export function encodeWriteValue(
  text: string,
  format: ReadFormat,
  size = 1,
  order: ByteOrderName = 'little',
): WriteEncoding {
  const words = Math.max(1, Math.trunc(size) || 1)
  const raw = text.trim()
  if (raw === '') return { ok: false, key: 'client.writeErr.empty' }

  const minWords = defaultSizeFor(format)
  if (words < minWords) {
    return { ok: false, key: 'client.writeErr.tooFewWords', params: { format, words: minWords } }
  }

  const bytes = new Uint8Array(words * 2)
  const view = new DataView(bytes.buffer)

  switch (format) {
    case 'bool': {
      const token = raw.toLowerCase()
      const bit = token === 'true' || token === '1' || token === 'on' ? 1 : token === 'false' || token === '0' || token === 'off' ? 0 : null
      if (bit === null) return { ok: false, key: 'client.writeErr.bool' }
      bytes[0] = bit
      break
    }
    case 'hex':
    case 'bin': {
      const digits = toBinaryDigits(raw, format)
      if (digits === null) return { ok: false, key: format === 'hex' ? 'client.writeErr.hex' : 'client.writeErr.bin' }
      const padded = digits.padStart(Math.ceil(digits.length / 8) * 8, '0')
      const count = padded.length / 8
      if (count > bytes.length) {
        return { ok: false, key: 'client.writeErr.tooLarge', params: { words, bytes: bytes.length } }
      }
      // 表示は上位バイト（上位ビット）先頭。メモリ列はリトルエンディアンなので末尾から読む。
      for (let i = 0; i < count; i++) {
        const end = padded.length - i * 8
        bytes[i] = parseInt(padded.slice(end - 8, end), 2)
      }
      break
    }
    case 'float': {
      const v = Number(raw)
      if (!Number.isFinite(v)) return { ok: false, key: 'client.writeErr.number', params: { value: raw, format } }
      const f32 = Math.fround(v)
      if (!Number.isFinite(f32)) return { ok: false, key: 'client.writeErr.floatRange', params: { format } }
      view.setFloat32(0, f32, true)
      break
    }
    default: {
      const v = Number(raw)
      if (!Number.isFinite(v)) return { ok: false, key: 'client.writeErr.number', params: { value: raw, format } }
      if (!Number.isInteger(v)) return { ok: false, key: 'client.writeErr.integer', params: { format } }
      const range = writeRanges[format]
      if (range && (v < range[0] || v > range[1])) {
        return { ok: false, key: 'client.writeErr.range', params: { format, min: range[0], max: range[1] } }
      }
      if (format === 'short') view.setInt16(0, v, true)
      else if (format === 'int') view.setInt32(0, v, true)
      else if (format === 'uint') view.setUint32(0, v, true)
      else view.setUint16(0, v, true)
      break
    }
  }

  const out = order === 'little' ? bytes : normalizeOrder(bytes, order)
  return { ok: true, bytes: Array.from(out) }
}

/**
 * @deprecated 16bit 1 語前提の旧ヘルパー。新規コードは {@link formatBytes} を使うこと (#74)。
 * ワード値が無い場合はバイト列の 16 進表現にフォールバックする。
 */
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
    case 'bool':
      return word !== 0 ? 'true' : 'false'
    default:
      return String(word)
  }
}
