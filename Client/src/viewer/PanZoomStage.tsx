// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { Rect } from '../drawio/parse'
import { fitRect, focusRect, panBy, Size, View, zoomAt } from '../drawio/geometry'

/**
 * Viewport with pan (drag) and zoom (wheel, buttons) over content in world coordinates. The
 * children are laid out in world units (absolute positions) and scaled with one CSS transform, so
 * the diagram (SVG) and the PDF (canvas + overlay boxes) share the same zoom logic.
 *
 * `focus` zooms to a world rectangle whenever it or `focusToken` changes (selection from outside).
 */
export function PanZoomStage({
  world,
  focus,
  focusToken,
  onBackgroundClick,
  children,
  label,
}: {
  world: Rect
  focus?: Rect | null
  focusToken?: string | number | null
  onBackgroundClick?: () => void
  children: ReactNode
  label: string
}) {
  const viewportRef = useRef<HTMLDivElement>(null)
  const [size, setSize] = useState<Size | null>(null)
  const [view, setView] = useState<View | null>(null)
  const drag = useRef<{ x: number; y: number; moved: boolean } | null>(null)
  const suppressClick = useRef(false)

  // Viewport size
  useLayoutEffect(() => {
    const el = viewportRef.current
    if (!el) return
    const measure = () => setSize({ width: el.clientWidth, height: el.clientHeight })
    measure()
    if (typeof ResizeObserver === 'undefined') return
    const ro = new ResizeObserver(measure)
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  const fitAll = useCallback(() => {
    if (size && size.width > 0 && size.height > 0) setView(fitRect(world, size))
  }, [size, world])

  // First layout, new content: show everything – unless an element is to be focused.
  // Adjusted during render, not in an effect: only on new content or a first size.
  const worldKey = `${world.x},${world.y},${world.width},${world.height}`
  const hasSize = !!size && size.width > 0
  const contentKey = hasSize ? worldKey : null
  const [shownContent, setShownContent] = useState<string | null>(null)
  if (shownContent !== contentKey) {
    setShownContent(contentKey)
    if (hasSize) setView(focus ? focusRect(focus, size!) : fitRect(world, size!))
  }

  // Selection from outside: only when the focus or its token changes.
  const focusKey = focus ? `${focus.x},${focus.y},${focus.width},${focus.height}` : ''
  const focusRun = `${focusKey}|${focusToken ?? ''}`
  const [shownFocus, setShownFocus] = useState(focusRun)
  if (shownFocus !== focusRun) {
    setShownFocus(focusRun)
    if (focus && size && size.width > 0) setView(focusRect(focus, size))
  }

  // Wheel zoom needs a non-passive listener to prevent page scrolling.
  useEffect(() => {
    const el = viewportRef.current
    if (!el) return
    const onWheel = (e: WheelEvent) => {
      e.preventDefault()
      const r = el.getBoundingClientRect()
      const factor = Math.exp(-e.deltaY * 0.0015)
      setView((v) => (v ? zoomAt(v, factor, { x: e.clientX - r.left, y: e.clientY - r.top }) : v))
    }
    el.addEventListener('wheel', onWheel, { passive: false })
    return () => el.removeEventListener('wheel', onWheel)
  }, [])

  const onPointerDown = (e: React.PointerEvent) => {
    if (e.button !== 0) return
    drag.current = { x: e.clientX, y: e.clientY, moved: false }
    const move = (ev: PointerEvent) => {
      const d = drag.current
      if (!d) return
      const dx = ev.clientX - d.x
      const dy = ev.clientY - d.y
      if (!d.moved && Math.hypot(dx, dy) < 4) return
      d.moved = true
      d.x = ev.clientX
      d.y = ev.clientY
      setView((v) => (v ? panBy(v, dx, dy) : v))
    }
    const up = () => {
      suppressClick.current = !!drag.current?.moved
      drag.current = null
      window.removeEventListener('pointermove', move)
      window.removeEventListener('pointerup', up)
    }
    window.addEventListener('pointermove', move)
    window.addEventListener('pointerup', up)
  }

  const zoomButton = (factor: number) => {
    if (!size) return
    setView((v) => (v ? zoomAt(v, factor, { x: size.width / 2, y: size.height / 2 }) : v))
  }

  return (
    <div className="relative min-h-0 flex-1 overflow-hidden bg-white">
      <div
        ref={viewportRef}
        role="application"
        aria-label={label}
        className="absolute inset-0 cursor-grab touch-none select-none active:cursor-grabbing"
        onPointerDown={onPointerDown}
        onClickCapture={(e) => {
          if (suppressClick.current) {
            e.stopPropagation()
            suppressClick.current = false
          }
        }}
        onClick={(e) => {
          if (e.target === e.currentTarget || (e.target as HTMLElement).dataset?.background === '1') onBackgroundClick?.()
        }}
      >
        {/* Always mounted (children such as the PDF canvas need their element); hidden until the first view. */}
        <div
          className="absolute left-0 top-0 origin-top-left"
          style={view ? { transform: `translate(${view.tx}px, ${view.ty}px) scale(${view.scale})` } : { visibility: 'hidden' }}
        >
          {children}
        </div>
      </div>
      <div className="absolute right-2 top-2 flex flex-col gap-1 rounded-md border border-gray-200 bg-white/90 p-1 shadow-sm">
        <button type="button" className="h-7 w-7 rounded text-sm hover:bg-gray-100" onClick={() => zoomButton(1.25)} aria-label="Vergrößern" title="Vergrößern">＋</button>
        <button type="button" className="h-7 w-7 rounded text-sm hover:bg-gray-100" onClick={() => zoomButton(0.8)} aria-label="Verkleinern" title="Verkleinern">－</button>
        <button type="button" className="h-7 w-7 rounded text-xs hover:bg-gray-100" onClick={fitAll} aria-label="Alles zeigen" title="Alles zeigen">⤢</button>
        {focus && (
          <button type="button" className="h-7 w-7 rounded text-xs hover:bg-gray-100" onClick={() => size && setView(focusRect(focus, size))} aria-label="Zur Auswahl" title="Zur Auswahl">◎</button>
        )}
      </div>
      {view && <div className="pointer-events-none absolute bottom-1 left-2 text-[10px] text-gray-400">{Math.round(view.scale * 100)} %</div>}
    </div>
  )
}
