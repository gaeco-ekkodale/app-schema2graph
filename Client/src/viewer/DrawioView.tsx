// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { memo, useMemo } from 'react'
import type { DrawioCell, DrawioPage, Point, Rect } from '../drawio/parse'
import { arrowHead, cellRect, routeEdge, unionRects, wrapLines } from '../drawio/geometry'
import { decodeStencil, renderStencil, stencilArgument } from '../drawio/stencil'
import { PanZoomStage } from './PanZoomStage'
import { MARK_COLORS, type Mark } from './marks'

// Read-only SVG rendering of one drawio page, close to draw.io: boxes, ellipses, rhombi, text
// (also rotated), stencil symbols (src/drawio/stencil.ts) and edges. The drawio is the normal
// schematic the user knows; it is never edited or generated here.

/** What the view needs to know of an element of the plant: which cells belong to it. */
export interface DiagramElement {
  key: string
  cellId?: string | null
  /** Text cell that labels the element (zoom and highlight include it). */
  labelCellId?: string | null
  name?: string
}

const color = (v: string | undefined, fallback: string) => (v === undefined || v === '' ? fallback : v === 'none' ? 'none' : v)

function VertexLabel({ cell, rect }: { cell: DrawioCell; rect: Rect }) {
  const s = cell.style
  const fontSize = Number(s.fontSize) || 11
  const textLines = s.whiteSpace === 'wrap' ? wrapLines(cell.lines, rect.width - 4, fontSize) : cell.lines
  if (!textLines.length) return null
  const align = s.align ?? 'center'
  const vAlign = s.verticalAlign ?? 'middle'
  const sizes = textLines.map((l) => l.size ?? fontSize)
  const heights = sizes.map((sz) => sz * 1.2)
  const total = heights.reduce((a, b) => a + b, 0)
  const spacingLeft = Number(s.spacingLeft ?? s.spacing ?? 2) || 2
  const x = align === 'left' ? rect.x + spacingLeft : align === 'right' ? rect.x + rect.width - 2 : rect.x + rect.width / 2
  const top = vAlign === 'top' ? rect.y + 3 : vAlign === 'bottom' ? rect.y + rect.height - total - 2 : rect.y + rect.height / 2 - total / 2
  const anchor = align === 'left' ? 'start' : align === 'right' ? 'end' : 'middle'
  const cellBold = (Number(s.fontStyle) & 1) === 1
  const cellItalic = (Number(s.fontStyle) & 2) === 2
  // Baseline of each line: the heights of the lines up to it, from the top.
  const bottoms = heights.reduce<number[]>((acc, h) => [...acc, (acc.length ? acc[acc.length - 1] : top) + h], [])
  return (
    <text x={x} fontFamily="Helvetica, Arial, sans-serif" fill={color(s.fontColor, '#1f2937')} textAnchor={anchor} pointerEvents="none">
      {textLines.map((l, i) => {
        return (
          <tspan
            key={i}
            x={x}
            y={bottoms[i] - heights[i] * 0.22}
            fontSize={sizes[i]}
            fontWeight={l.bold || cellBold ? 700 : 400}
            fontStyle={l.italic || cellItalic ? 'italic' : undefined}
            fill={l.color}
          >
            {l.text}
          </tspan>
        )
      })}
    </text>
  )
}

type LineJoin = 'round' | 'miter' | 'bevel'
type LineCap = 'round' | 'butt' | 'square'

function StencilShape({ cell, rect }: { cell: DrawioCell; rect: Rect }) {
  const s = cell.style
  const arg = stencilArgument(s.shape)
  const shape = arg ? decodeStencil(arg) : null
  if (!shape) return <rect x={rect.x} y={rect.y} width={rect.width} height={rect.height} fill="#f8fafc" stroke="#475569" />
  const parts = renderStencil(shape, rect, {
    fillColor: color(s.fillColor, '#ffffff'),
    strokeColor: color(s.strokeColor, '#000000'),
    strokeWidth: Number(s.strokeWidth) || 1,
    fontColor: s.fontColor,
    flipH: s.flipH === '1',
    flipV: s.flipV === '1',
  })
  return (
    <>
      {parts.map((p, i) =>
        p.kind === 'path' ? (
          <path
            key={i}
            d={p.d}
            fill={p.fill}
            stroke={p.stroke}
            strokeWidth={p.strokeWidth}
            strokeDasharray={p.dash}
            opacity={p.opacity}
            strokeLinejoin={p.lineJoin as LineJoin | undefined}
            strokeLinecap={p.lineCap as LineCap | undefined}
          />
        ) : (
          <text key={i} x={p.x} y={p.y} fontSize={p.fontSize} fill={p.color} textAnchor={p.anchor} dominantBaseline={p.baseline} fontFamily="Helvetica, Arial, sans-serif">
            {p.text}
          </text>
        ),
      )}
    </>
  )
}

function Vertex({ cell, elementKey, title, onSelect }: { cell: DrawioCell; elementKey?: string; title?: string; onSelect?: (key: string) => void }) {
  const r = cell.bounds
  if (!r || (r.width <= 0 && r.height <= 0)) return null
  const s = cell.style
  const isText = cell.baseStyle === 'text' || s.text === ''
  const stencil = !!stencilArgument(s.shape)
  const fill = color(s.fillColor, isText ? 'none' : '#ffffff')
  const stroke = color(s.strokeColor, isText ? 'none' : '#000000')
  const strokeWidth = Number(s.strokeWidth) || 1
  const dash = s.dashed === '1' ? (s.dashPattern ? s.dashPattern.replace(/\s+/g, ' ') : '4 3') : undefined
  const ellipse = cell.baseStyle === 'ellipse' || s.shape === 'ellipse' || s.ellipse === ''
  const rhombus = cell.baseStyle === 'rhombus' || s.shape === 'rhombus'
  const rotation = Number(s.rotation) || 0
  const key = elementKey
  const transform = rotation ? `rotate(${rotation} ${r.x + r.width / 2} ${r.y + r.height / 2})` : undefined
  const common = { fill, stroke, strokeWidth, strokeDasharray: dash }

  let shape
  if (stencil) {
    shape = <StencilShape cell={cell} rect={r} />
  } else if (ellipse) {
    shape = <ellipse cx={r.x + r.width / 2} cy={r.y + r.height / 2} rx={r.width / 2} ry={r.height / 2} {...common} />
  } else if (rhombus) {
    const cx = r.x + r.width / 2
    const cy = r.y + r.height / 2
    shape = <polygon points={`${cx},${r.y} ${r.x + r.width},${cy} ${cx},${r.y + r.height} ${r.x},${cy}`} {...common} />
  } else {
    const rounded = s.rounded === '1'
    const arc = rounded ? (Math.min(r.width, r.height) * (Number(s.arcSize) || 15)) / 100 : 0
    shape = <rect x={r.x} y={r.y} width={r.width} height={r.height} rx={arc} ry={arc} {...common} />
  }

  return (
    <g
      transform={transform}
      data-cell={cell.id}
      data-key={key}
      className={key && onSelect ? 'cursor-pointer' : undefined}
      onClick={
        key && onSelect
          ? (e) => {
              e.stopPropagation()
              onSelect(key)
            }
          : undefined
      }
    >
      {shape}
      <VertexLabel cell={cell} rect={r} />
      {key && <title>{title ?? key}</title>}
    </g>
  )
}

function Marker({ kind, from, tip, stroke, size }: { kind: string; from: Point; tip: Point; stroke: string; size: number }) {
  if (!kind || kind === 'none') return null
  if (kind === 'diamond' || kind === 'diamondThin') {
    const dx = tip.x - from.x
    const dy = tip.y - from.y
    const len = Math.hypot(dx, dy) || 1
    const ux = dx / len
    const uy = dy / len
    const w = kind === 'diamondThin' ? size * 0.35 : size * 0.5
    const back = { x: tip.x - ux * size * 1.6, y: tip.y - uy * size * 1.6 }
    const mid = { x: tip.x - ux * size * 0.8, y: tip.y - uy * size * 0.8 }
    const pts = [tip, { x: mid.x - uy * w, y: mid.y + ux * w }, back, { x: mid.x + uy * w, y: mid.y - ux * w }]
    return <polygon points={pts.map((p) => `${p.x},${p.y}`).join(' ')} fill="#ffffff" stroke={stroke} />
  }
  if (kind === 'oval') return <circle cx={tip.x} cy={tip.y} r={size / 3} fill={stroke} />
  const head = arrowHead(from, tip, size)
  if (kind === 'open') {
    return <polyline points={`${head[1].x},${head[1].y} ${tip.x},${tip.y} ${head[2].x},${head[2].y}`} fill="none" stroke={stroke} />
  }
  return <polygon points={head.map((p) => `${p.x},${p.y}`).join(' ')} fill={stroke} stroke={stroke} />
}

function Edge({ cell, page }: { cell: DrawioCell; page: DrawioPage }) {
  const pts = routeEdge(cell, page)
  if (!pts || pts.length < 2) return null
  const s = cell.style
  const stroke = color(s.strokeColor, '#000000')
  if (stroke === 'none') return null
  const strokeWidth = Number(s.strokeWidth) || 1
  const dash = s.dashed === '1' ? (s.dashPattern ? s.dashPattern.replace(/\s+/g, ' ') : '4 3') : undefined
  const size = (Number(s.endSize) || 6) + strokeWidth
  const end = s.endArrow ?? 'classic'
  const start = s.startArrow ?? 'none'
  const text = cell.text
  // Label at the middle of the longest segment
  let best = 0
  let mid = pts[0]
  for (let i = 1; i < pts.length; i++) {
    const len = Math.hypot(pts[i].x - pts[i - 1].x, pts[i].y - pts[i - 1].y)
    if (len > best) {
      best = len
      mid = { x: (pts[i].x + pts[i - 1].x) / 2, y: (pts[i].y + pts[i - 1].y) / 2 }
    }
  }
  return (
    <g data-cell={cell.id} pointerEvents="none">
      <polyline points={pts.map((p) => `${p.x},${p.y}`).join(' ')} fill="none" stroke={stroke} strokeWidth={strokeWidth} strokeDasharray={dash} strokeLinejoin="round" />
      <Marker kind={end} from={pts[pts.length - 2]} tip={pts[pts.length - 1]} stroke={stroke} size={size} />
      <Marker kind={start} from={pts[1]} tip={pts[0]} stroke={stroke} size={size} />
      {text && (
        <text x={mid.x} y={mid.y - 3} fontSize={Number(s.fontSize) || 9} textAnchor="middle" fill="#374151" stroke="#ffffff" strokeWidth={3} paintOrder="stroke">
          {text.replace(/\n/g, ' ')}
        </text>
      )}
    </g>
  )
}

const PageSvg = memo(function PageSvg({
  page,
  world,
  keyOfCell,
  titleOfKey,
  onSelect,
}: {
  page: DrawioPage
  world: Rect
  keyOfCell: Map<string, string>
  titleOfKey: Map<string, string>
  onSelect?: (key: string) => void
}) {
  return (
    <svg
      width={world.width}
      height={world.height}
      viewBox={`${world.x} ${world.y} ${world.width} ${world.height}`}
      style={{ position: 'absolute', left: world.x, top: world.y, overflow: 'visible' }}
    >
      <rect x={world.x} y={world.y} width={world.width} height={world.height} fill="#ffffff" data-background="1" />
      {page.cells.map((c) => {
        if (c.vertex) {
          const k = keyOfCell.get(c.id)
          return <Vertex key={c.id} cell={c} elementKey={k} title={k ? titleOfKey.get(k) : undefined} onSelect={onSelect} />
        }
        return c.edge ? <Edge key={c.id} cell={c} page={page} /> : null
      })}
    </svg>
  )
})

/** Outline drawn over a cell (selection, marks). */
function Outline({ rect, colour, width }: { rect: Rect; colour: string; width: number }) {
  return (
    <rect
      x={rect.x - 4}
      y={rect.y - 4}
      width={rect.width + 8}
      height={rect.height + 8}
      rx={4}
      fill="none"
      stroke={colour}
      strokeWidth={width}
      pointerEvents="none"
    />
  )
}

export function DrawioView({
  page,
  elements,
  selectedKey,
  focusToken,
  marks,
  onSelect,
}: {
  page: DrawioPage
  /** Elements of the plant with their cells (symbol and label). */
  elements?: DiagramElement[]
  selectedKey?: string | null
  focusToken?: string | number | null
  marks?: Record<string, Mark>
  onSelect?: (key: string | null) => void
}) {
  const world = useMemo<Rect>(() => {
    const b = page.bounds
    const pad = 20
    return { x: b.x - pad, y: b.y - pad, width: b.width + 2 * pad, height: b.height + 2 * pad }
  }, [page])

  // element key <-> cells (symbol and label)
  const { keyOfCell, titleOfKey, rectOfKey } = useMemo(() => {
    const keyOfCell = new Map<string, string>()
    const titleOfKey = new Map<string, string>()
    const cellsOfKey = new Map<string, DrawioCell[]>()
    const add = (key: string, cellId: string | null | undefined) => {
      const cell = cellId ? page.byId.get(cellId) : undefined
      if (!cell) return
      keyOfCell.set(cell.id, key)
      cellsOfKey.set(key, [...(cellsOfKey.get(key) ?? []), cell])
    }
    for (const e of elements ?? []) {
      add(e.key, e.cellId ?? e.key)
      add(e.key, e.labelCellId)
      titleOfKey.set(e.key, e.name ? `${e.name} · ${e.key}` : e.key)
    }
    const rectOfKey = (key: string): Rect | null => {
      const cells = cellsOfKey.get(key)
      return cells ? unionRects(cells.map((c) => cellRect(c, page))) : null
    }
    return { keyOfCell, titleOfKey, rectOfKey }
  }, [page, elements])

  const focus = selectedKey ? rectOfKey(selectedKey) : null

  return (
    <PanZoomStage world={world} focus={focus} focusToken={focusToken} onBackgroundClick={() => onSelect?.(null)} label="drawio-Diagramm">
      <PageSvg page={page} world={world} keyOfCell={keyOfCell} titleOfKey={titleOfKey} onSelect={onSelect ?? undefined} />
      <svg
        width={world.width}
        height={world.height}
        viewBox={`${world.x} ${world.y} ${world.width} ${world.height}`}
        style={{ position: 'absolute', left: world.x, top: world.y, overflow: 'visible', pointerEvents: 'none' }}
      >
        {marks &&
          Object.entries(marks).map(([key, mark]) => {
            const r = rectOfKey(key)
            return r ? <Outline key={key} rect={r} colour={MARK_COLORS[mark]} width={2} /> : null
          })}
        {focus && <Outline rect={focus} colour="#2563eb" width={3} />}
      </svg>
    </PanZoomStage>
  )
}
