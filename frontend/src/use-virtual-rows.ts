import { useCallback, useEffect, useRef, useState } from 'react'
import type { RefObject, UIEvent } from 'react'

/**
 * 長い表を DOM に載せすぎないための最小限の仮想スクロール (#131)。
 *
 * 行高を固定した行を、スクロール位置に応じて表示範囲分だけ描画する。
 * 監視一覧（DeviceMonitor）と、これから作るメモリマップビュー（#138）で共用する前提の小さなフック。
 *
 * @param total 全行数
 * @param rowHeight 1 行の高さ（px）
 * @param viewportH コンテナの表示高さ（px）。省略するとコンテナを実測する
 * @param overscan 表示範囲の上下に余分に描く行数
 */
export function useVirtualRows(
  total: number,
  rowHeight: number,
  viewportH?: number,
  overscan = 4,
): {
  containerRef: RefObject<HTMLDivElement | null>
  scrollTop: number
  onScroll: (e: UIEvent<HTMLDivElement>) => void
  startIndex: number
  endIndex: number
  topPad: number
  bottomPad: number
} {
  const containerRef = useRef<HTMLDivElement | null>(null)
  const [scrollTop, setScrollTop] = useState(0)
  const [measuredH, setMeasuredH] = useState(0)

  useEffect(() => {
    const el = containerRef.current
    if (!el || viewportH) return
    const update = () => setMeasuredH(el.clientHeight)
    update()
    const ro = new ResizeObserver(update)
    ro.observe(el)
    return () => ro.disconnect()
  }, [viewportH])

  const onScroll = useCallback((e: UIEvent<HTMLDivElement>) => setScrollTop(e.currentTarget.scrollTop), [])

  const height = viewportH ?? measuredH
  const perPage = Math.max(1, Math.ceil(height / rowHeight) + overscan * 2)
  const startIndex = Math.max(0, Math.floor(scrollTop / rowHeight) - overscan)
  const endIndex = Math.min(total, startIndex + perPage)
  const topPad = startIndex * rowHeight
  const bottomPad = Math.max(0, (total - endIndex) * rowHeight)

  return { containerRef, scrollTop, onScroll, startIndex, endIndex, topPad, bottomPad }
}
