import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card } from '../components/ui'
import { useAppState } from '../app-context'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useDeviceTypes } from '../use-device-types'
import { useVirtualRows } from '../use-virtual-rows'
import { api } from '../api/client'
import { encodeWriteValue } from '../format'
import type { DeviceInfoDto, DeviceReadRequest, DynamicValueDto } from '../api/types'
import { toRule } from '../components/dynamics-model'

/**
 * アドレス空間を 4 階調のグリッドで俯瞰するメモリマップビュー (#138)。
 *
 * - ウィンドウ（先頭アドレス + サイズ）だけをバルク読みし、監視間隔（pls.monitor の intervalMs）で差分ポーリングする。
 * - 種別はビット / ワードのどちらか一方だけを表示する（別ビュー）。32bit ルールは複数セルを同じルール ID で結ぶ。
 * - セルクリックから「監視に追加」「ルールを追加」「この値を書き込む」へ 1 操作で遷移する。
 * - 一覧は行ごと仮想スクロールする (#130/#131 の仮想化方針と共用)。
 */

/** 監視画面と同じ更新間隔設定を読み、既定にフォールバックする (#138: pls.monitor を再利用)。 */
function loadMonitorIntervalMs(): number {
  try {
    const raw = localStorage.getItem('pls.monitor')
    if (!raw) return 2000
    const parsed = JSON.parse(raw) as { intervalMs?: unknown }
    return typeof parsed.intervalMs === 'number' && parsed.intervalMs >= 250 ? parsed.intervalMs : 2000
  } catch {
    return 2000
  }
}

const PAGE_SIZES = [128, 256, 512, 1024, 2048, 4096] as const
const DENSITIES = [8, 16, 32] as const
/** 1 行（セル列）の高さ。仮想スクロールの範囲計算に使う (#138)。 */
const ROW_HEIGHT = 30
/** 行頭ラベル（開始アドレス）の幅 (#138)。 */
const LABEL_W = 56
/** セル最小幅。密度 32 でも 16 進 4 桁（10 進 5 桁）が読める幅を確保し、はみ出したら横スクロール (#138)。 */
const CELL_MIN_W = 34

type CellState = 'unset' | 'written' | 'rule' | 'changed'

interface Cell {
  addr: number
  /** 未読（範囲外・取得失敗を含む）は空配列 */
  bytes: number[]
  state: CellState
  rules: string[]
}

interface MenuTarget {
  addr: number
  x: number
  y: number
}

function msg(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

export function MemoryMap() {
  const { sims, addWatch } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const [serverId, setServerId] = useState('')
  const sim = running.find((s) => (s.serverId ?? '') === serverId) ?? running[0]
  const targetId = sim?.serverId ?? ''

  const deviceTypes = useDeviceTypes(sim?.protocol, sim?.series)
  const [kind, setKind] = useState<'word' | 'bit'>('word')
  const [type, setType] = useState('D')
  const [start, setStart] = useState(0)
  const [jump, setJump] = useState('')
  const [pageSize, setPageSize] = useState<number>(512)
  const [cellsPerRow, setCellsPerRow] = useState<number>(16)
  // 値の表記。16 進と 10 進の両方をサポート (#138)。
  const [base, setBase] = useState<'hex' | 'dec'>('hex')
  const [auto, setAuto] = useState(true)
  const intervalMs = useRef(0)
  useEffect(() => {
    intervalMs.current = loadMonitorIntervalMs()
  }, [])

  // 選択中のシミュレーターに実在する種別だけを使い、ビット / ワードを分けて見せる (#138)。
  const typeChoices = useMemo(() => (deviceTypes ?? []).filter((d) => d.isWord === (kind === 'word')), [deviceTypes, kind])
  useEffect(() => {
    if (typeChoices.length === 0) return
    // oxlint-disable-next-line react/set-state-in-effect
    if (!typeChoices.some((d) => d.type === type)) setType(typeChoices[0].type)
    // type は選択肢の整合にだけ使うので意図的に依存から外す
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [typeChoices])

  const info: DeviceInfoDto | undefined = typeChoices.find((d) => d.type === type)
  const minAddr = info?.minAddress ?? 0
  const maxAddr = info?.maxAddress ?? null

  // ---- 読み取り -----------------------------------------------------------
  const [cells, setCells] = useState<Cell[]>([])
  const [tickAt, setTickAt] = useState<string>('')
  const prevSig = useRef<Map<number, string>>(new Map())
  const abortRef = useRef<AbortController | null>(null)
  const genRef = useRef(0)

  const readWindow = useCallback(async () => {
    if (!targetId || !type) return
    abortRef.current?.abort()
    const ctrl = new AbortController()
    abortRef.current = ctrl
    const gen = ++genRef.current

    try {
      // 範囲不明でもウィンドウ移動は止めないが、既知 max を超えるセルは読まない (#138)。
      const addrs: number[] = []
      for (let a = start; a < start + pageSize; a++) {
        if (a < minAddr) continue
        if (maxAddr !== null && a > maxAddr) break
        addrs.push(a)
      }
      if (addrs.length === 0) {
        setCells([])
        return
      }

      // 1 項目 = 1 アドレスでバルク読み (#131 の bulk-read に相乗り)。
      // 連続範囲を 1 項目 (size>1) にまとめられない: GetDeviceWords は範囲内に未設定語があると
      // 全体 null を返すため、sparse なメモリマップではチャンク読みが成立しない。
      // ページ上限 4096 はサーバーの MaxBulkReadItems=5000 に収まる。
      const items: DeviceReadRequest[] = addrs.map((a) => ({ type, address: a, size: 1 }))
      const res = await api.bulkRead(targetId, items, ctrl.signal)
      if (gen !== genRef.current) return

      // ルールで色を塗るため、適用中のルールを同じ tick で引き直す (#138)。
      let rules: DynamicValueDto[] = []
      try {
        rules = await api.listDynamics(targetId)
        if (gen !== genRef.current) return
      } catch {
        /* ルールが引けなくても値の色は維持する */
      }
      const byAddr = new Map<string, string[]>()
      for (const r of rules) {
        if (!r.enabled) continue
        const span = Math.max(1, r.resolvedSize || 1)
        for (let k = 0; k < span; k++) {
          // 種別キーで保持しないと、D のルールが M の同じ番号のセルを誤って塗る (#138)。
          const key = `${r.type.toUpperCase()}\u0000${r.address + k}`
          const list = byAddr.get(key) ?? []
          list.push(r.id || `${r.type}${r.address}`)
          byAddr.set(key, list)
        }
      }

      // snapshot をセルへ展開し、前 tick との差分で「直近変化」を判定する (#138)。
      // 1 項目 = 1 アドレスなので、結果は要求順そのまま (#131)。
      const flat: number[][] = res.items.map((snap) => snap.bytes)
      const next: Cell[] = addrs.map((a, i) => {
        const bytes = flat[i] ?? []
        const sig = bytes.join(',')
        const changed = prevSig.current.has(a) && prevSig.current.get(a) !== sig && bytes.length > 0
        prevSig.current.set(a, sig)
        const ruleIds = byAddr.get(`${type.toUpperCase()}\u0000${a}`) ?? []
        const state: CellState = changed ? 'changed' : ruleIds.length > 0 ? 'rule' : bytes.length === 0 ? 'unset' : 'written'
        return { addr: a, bytes, state, rules: ruleIds }
      })
      setCells(next)
      setTickAt(new Date().toLocaleTimeString(undefined, { hour12: false }))
    } catch (e) {
      if (ctrl.signal.aborted) return
      toast.push(t('map.toast.readFailed', { msg: msg(e) }), 'error')
    }
  }, [maxAddr, minAddr, pageSize, start, targetId, t, toast, type])

  useEffect(() => {
    // 間隔設定は pls.monitor 再利用のためマウント時にのみ読む (#138)
    // oxlint-disable-next-line react/set-state-in-effect
    void readWindow()
    if (!auto) return
    const id = setInterval(() => void readWindow(), Math.max(250, intervalMs.current || 2000))
    return () => clearInterval(id)
  }, [auto, readWindow])

  // 画面を離れるとき進行中の読み取りを取り消す (#131 と同じ作法)。
  useEffect(() => () => abortRef.current?.abort(), [])

  // 対象・種別・ウィンドウが変わったら前 tick との差分を捨てて再取得する。
  useEffect(() => {
    prevSig.current = new Map()
  }, [kind, type, start, pageSize, targetId])

  // ---- ナビゲーション -----------------------------------------------------
  const pageStart = (a: number) => {
    let v = Math.floor(a / pageSize) * pageSize
    if (v < minAddr) v = minAddr
    setStart(v)
    setJump('')
  }
  const onJump = () => {
    const v = Number(jump.trim())
    if (!Number.isFinite(v) || v < 0) return
    pageStart(v)
  }
  const canPrev = start > minAddr
  const canNext = maxAddr === null || start + pageSize <= maxAddr

  // ---- セル描画（仮想スクロール） ------------------------------------------
  const rows = Math.ceil(cells.length / cellsPerRow)
  const { containerRef, onScroll, startIndex, endIndex, topPad, bottomPad } = useVirtualRows(rows, ROW_HEIGHT)

  const wordValue = (c: Cell): number => (c.bytes[1] ?? 0) * 256 + (c.bytes[0] ?? 0)
  const cellText = (c: Cell): string => {
    if (c.bytes.length === 0) return '—'
    if (kind === 'bit') return c.bytes[0] !== 0 ? '1' : '0'
    // 密度 32 でも値を出す。表記はトグルで 16 進 / 10 進を切り替え (#138)。
    return base === 'hex' ? wordValue(c).toString(16).toUpperCase().padStart(4, '0') : String(wordValue(c))
  }
  const cellTitle = (c: Cell): string => {
    const value = c.bytes.length === 0 ? t('map.cell.unset') : kind === 'bit' ? String(c.bytes[0] !== 0) : String((c.bytes[1] ?? 0) * 256 + (c.bytes[0] ?? 0))
    const rules = c.rules.length > 0 ? ` · ${t('map.cell.rules')}: ${c.rules.join(', ')}` : ''
    return `${type}${c.addr} = ${value}${rules}`
  }

  // ---- クリックメニュー ---------------------------------------------------
  const [menu, setMenu] = useState<MenuTarget | null>(null)
  const [write, setWrite] = useState<{ addr: number } | null>(null)
  const [writeVal, setWriteVal] = useState('')
  const [writeBusy, setWriteBusy] = useState(false)

  useEffect(() => {
    if (!menu) return
    const close = () => setMenu(null)
    window.addEventListener('click', close)
    window.addEventListener('keydown', close)
    return () => {
      window.removeEventListener('click', close)
      window.removeEventListener('keydown', close)
    }
  }, [menu])

  const onCellClick = (e: React.MouseEvent, addr: number) => {
    e.stopPropagation()
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect()
    setMenu({ addr, x: box.left, y: box.bottom + 2 })
  }

  const doAddWatch = () => {
    if (!menu) return
    const addr = `${type}${menu.addr}`
    if (addWatch(addr, targetId)) toast.push(t('dash.toast.deviceAdded', { addr }), 'success')
    else toast.push(t('dash.toast.deviceExists', { addr }), 'warn')
    setMenu(null)
  }

  const doAddRule = async () => {
    if (!menu || !targetId) return
    const addr = menu.addr
    setMenu(null)
    try {
      const existing = await api.listDynamics(targetId)
      const rule = {
        type,
        address: addr,
        mode: 'increment' as const,
        intervalMs: 2000,
        step: 1,
        min: 0,
        max: kind === 'word' ? 0xffff : 1,
        wrap: true,
        values: [],
        periodMs: 0,
        enabled: true,
      }
      await api.replaceDynamics(targetId, [...existing.map(toRule), rule])
      toast.push(t('map.toast.ruleAdded', { addr: `${type}${addr}` }), 'success')
      void readWindow()
    } catch (e) {
      toast.push(t('map.toast.ruleFailed', { msg: msg(e) }), 'error')
    }
  }

  const doWrite = async () => {
    if (!write) return
    const enc = encodeWriteValue(writeVal, kind === 'word' ? 'ushort' : 'bool')
    if (!enc.ok) {
      toast.push(t(enc.key, enc.params ?? {}), 'error')
      return
    }
    setWriteBusy(true)
    try {
      await api.writeDevice(targetId, type, write.addr, { bytes: enc.bytes })
      toast.push(t('map.toast.written', { addr: `${type}${write.addr}` }), 'success')
      setWrite(null)
      setWriteVal('')
      void readWindow()
    } catch (e) {
      toast.push(t('map.toast.writeFailed', { msg: msg(e) }), 'error')
    } finally {
      setWriteBusy(false)
    }
  }

  // ---- CSV（表示ウィンドウのみ・BOM 付き UTF-8、#137 と同一方針） ----------
  const exportCsv = () => {
    const lines = ['address,type,hex,rules,state']
    for (const c of cells) {
      const hex = c.bytes.length === 0 ? '' : c.bytes.map((b) => b.toString(16).padStart(2, '0')).join(' ')
      lines.push(`${c.addr},${type},"${hex}","${c.rules.join(' ')}",${c.state}`)
    }
    const blob = new Blob([`\uFEFF${lines.join('\r\n')}`], { type: 'text/csv;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `memorymap-${type}-${start}-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '')}.csv`
    a.click()
    URL.revokeObjectURL(url)
  }

  const rangeLabel = maxAddr === null ? t('map.range.unknown', { min: minAddr }) : t('map.range', { min: minAddr, max: maxAddr })

  return (
    <div className="flex flex-col gap-4">
      <Card
        title={t('map.title')}
        actions={
          <>
            <label className="text-xs text-slate-400">
              {t('client.simulator')}
              <select className="field ml-2 w-36 font-mono sm:w-44" value={targetId} onChange={(e) => setServerId(e.target.value)}>
                {running.length === 0 && <option value="">-</option>}
                {running.map((s) => (
                  <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                    {s.serverId}
                  </option>
                ))}
              </select>
            </label>
            <label className="flex items-center gap-1.5 text-xs text-slate-400">
              <input type="checkbox" checked={auto} onChange={(e) => setAuto(e.target.checked)} className="accent-cyan-500" />
              {t('dash.monitor.auto')}
            </label>
            <button className="btn btn-ghost" onClick={() => void readWindow()} disabled={!targetId}>
              {t('dash.monitor.refresh')}
            </button>
            <button className="btn btn-ghost" onClick={exportCsv} disabled={cells.length === 0}>
              {t('map.export')}
            </button>
          </>
        }
      >
        <div className="mb-3 flex flex-wrap items-center gap-2">
          {/* ビット / ワードは別ビュー (#138) */}
          <div className="flex rounded-md border border-line p-0.5" role="radiogroup" aria-label={t('map.kind')}>
            {(['word', 'bit'] as const).map((k) => (
              <button
                key={k}
                role="radio"
                aria-checked={kind === k}
                className={`rounded px-2 py-1 text-xs ${kind === k ? 'bg-accent-600/20 text-accent-400' : 'text-slate-400'}`}
                onClick={() => setKind(k)}
              >
                {k === 'word' ? t('map.kind.word') : t('map.kind.bit')}
              </button>
            ))}
          </div>
          <label className="text-xs text-slate-400">
            {t('client.kind')}
            <select className="field ml-2 w-24 font-mono" value={type} onChange={(e) => setType(e.target.value)} disabled={typeChoices.length === 0}>
              {typeChoices.map((d) => (
                <option key={d.type} value={d.type}>
                  {d.type}
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('map.page')}
            <select className="field ml-2 w-24 font-mono" value={pageSize} onChange={(e) => setPageSize(Number(e.target.value))}>
              {PAGE_SIZES.map((n) => (
                <option key={n} value={n}>
                  {n}
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('map.perRow')}
            <select className="field ml-2 w-20 font-mono" value={cellsPerRow} onChange={(e) => setCellsPerRow(Number(e.target.value))}>
              {DENSITIES.map((n) => (
                <option key={n} value={n}>
                  {n}
                </option>
              ))}
            </select>
          </label>
          {/* 表記トグル: 16 進 / 10 進 (#138) */}
          <div className="flex rounded-md border border-line p-0.5" role="radiogroup" aria-label={t('map.base')}>
            {(
              [
                ['hex', '16進'],
                ['dec', '10進'],
              ] as const
            ).map(([b, label]) => (
              <button
                key={b}
                role="radio"
                aria-checked={base === b}
                className={`rounded px-2 py-1 text-xs ${base === b ? 'bg-accent-600/20 text-accent-400' : 'text-slate-400'}`}
                onClick={() => setBase(b)}
              >
                {label}
              </button>
            ))}
          </div>
          <label className="text-xs text-slate-400">
            {t('map.jump')}
            <input
              className="field ml-2 w-24 font-mono"
              placeholder={t('map.jumpPh')}
              value={jump}
              onChange={(e) => setJump(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') onJump()
              }}
            />
          </label>
          <div className="flex items-center gap-1">
            <button className="btn btn-ghost" onClick={() => pageStart(start - pageSize)} disabled={!canPrev} aria-label={t('map.prev')}>
              ◀
            </button>
            <span className="font-mono text-xs text-slate-300">
              {start}–{start + pageSize - 1}
            </span>
            <button className="btn btn-ghost" onClick={() => pageStart(start + pageSize)} disabled={!canNext} aria-label={t('map.next')}>
              ▶
            </button>
          </div>
          <span className="text-[11px] text-slate-500">{rangeLabel}</span>
          {tickAt && <span className="text-[11px] text-slate-500">{t('map.updatedAt', { at: tickAt })}</span>}
        </div>

        {/* 凡例（4 階調）(#138) */}
        <div className="mb-2 flex flex-wrap items-center gap-3 text-[11px] text-slate-400" role="status">
          {(
            [
              ['unset', 'map.legend.unset'],
              ['written', 'map.legend.written'],
              ['rule', 'map.legend.rule'],
              ['changed', 'map.legend.changed'],
            ] as const
          ).map(([state, key]) => (
            <span key={state} className="flex items-center gap-1.5">
              <span className={`map-cell map-cell--${state} inline-block h-3.5 w-3.5 rounded-sm`} aria-hidden="true" />
              {t(key)}
            </span>
          ))}
        </div>

        {running.length === 0 ? (
          <p className="py-8 text-center text-sm text-warn">{t('client.noSim')}</p>
        ) : (
          <div ref={containerRef} onScroll={onScroll} className="scroll-thin max-h-[60vh] overflow-auto" aria-label={t('map.title')}>
            {/* 列ヘッダー: オフセット番号。行は開始アドレスを左に示す (#138)。 */}
            <div className="sticky top-0 z-10 flex items-stretch bg-ink-900" style={{ height: 18 }}>
              <div style={{ width: LABEL_W }} className="shrink-0" />
              {Array.from({ length: cellsPerRow }, (_, o) => (
                <div key={o} className="map-gridlabel m-px w-0 grow font-mono text-[9px] leading-none" style={{ minWidth: CELL_MIN_W }}>
                  {base === 'hex' ? o.toString(16).toUpperCase() : String(o)}
                </div>
              ))}
            </div>
            {topPad > 0 && <div aria-hidden="true" style={{ height: topPad }} />}
            {Array.from({ length: endIndex - startIndex }, (_, i) => {
              const r = startIndex + i
              const row = cells.slice(r * cellsPerRow, r * cellsPerRow + cellsPerRow)
              return (
                <div key={r} className="flex items-stretch" style={{ height: ROW_HEIGHT }}>
                  <div style={{ width: LABEL_W }} className="map-gridlabel m-px flex shrink-0 items-center justify-end pr-1 font-mono text-[9px] leading-none">
                    {type}
                    {start + r * cellsPerRow}
                  </div>
                  {/* w-0 で flex-basis を 0 に揃える。basis auto だと 16 進文字列と '—' の内容幅が
                      基準になり、色付きセルだけ幅が広がってグリッドがずれる (#138)。
                      密度 32 では CELL_MIN_W で横スクロールさせても値を出す (#138)。 */}
                  {row.map((c) => (
                    <button
                      key={c.addr}
                      className={`map-cell map-cell--${c.state} m-px w-0 grow cursor-pointer font-mono text-[10px] leading-none`}
                      style={{ minWidth: CELL_MIN_W }}
                      title={cellTitle(c)}
                      onClick={(e) => onCellClick(e, c.addr)}
                    >
                      {cellText(c)}
                    </button>
                  ))}
                </div>
              )
            })}
            {bottomPad > 0 && <div aria-hidden="true" style={{ height: bottomPad }} />}
            {cells.length === 0 && <p className="py-8 text-center text-slate-500">{t('common.empty')}</p>}
          </div>
        )}
      </Card>

      {menu && (
        <div className="fixed z-40 rounded-md border border-line bg-ink-850 py-1 shadow-lg" style={{ left: menu.x, top: menu.y }} onClick={(e) => e.stopPropagation()}>
          <div className="px-3 py-1 font-mono text-[11px] text-accent-400">{`${type}${menu.addr}`}</div>
          <button className="block w-full px-3 py-1.5 text-left text-xs text-slate-200 hover:bg-ink-700" onClick={doAddWatch}>
            {t('map.menu.watch')}
          </button>
          <button className="block w-full px-3 py-1.5 text-left text-xs text-slate-200 hover:bg-ink-700" onClick={() => void doAddRule()}>
            {t('map.menu.rule')}
          </button>
          <button
            className="block w-full px-3 py-1.5 text-left text-xs text-slate-200 hover:bg-ink-700"
            onClick={() => {
              setWrite({ addr: menu.addr })
              setMenu(null)
            }}
          >
            {t('map.menu.write')}
          </button>
        </div>
      )}

      {write && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4" onClick={() => setWrite(null)}>
          <div className="w-full max-w-sm rounded-md border border-line bg-ink-850 p-4" onClick={(e) => e.stopPropagation()}>
            <div className="mb-3 text-sm font-semibold text-slate-100">{t('map.write.title', { addr: `${type}${write.addr}` })}</div>
            <label className="block text-xs text-slate-400">
              {kind === 'word' ? t('map.write.label.word') : t('map.write.label.bit')}
              <input
                className="field mt-1 block w-full font-mono"
                value={writeVal}
                autoFocus
                onChange={(e) => setWriteVal(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') void doWrite()
                }}
              />
            </label>
            <div className="mt-3 flex justify-end gap-2">
              <button className="btn btn-ghost" onClick={() => setWrite(null)}>
                {t('common.cancel')}
              </button>
              <button className="btn btn-primary" onClick={() => void doWrite()} disabled={writeBusy}>
                {writeBusy && <span className="spinner" aria-hidden="true" />}
                {t('map.write.submit')}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

export default MemoryMap
