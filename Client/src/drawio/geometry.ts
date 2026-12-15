// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { DrawioCell, DrawioPage, LabelLine, Point, Rect } from './parse'

// Pan/zoom math shared by the diagram and the PDF view, and the edge routing of the renderer.

/** World → screen: screen = world * scale + (tx, ty). */
export interface View {
  scale: number
  tx: number
  ty: number
}

export interface Size {
  width: number
  height: number
}

export const MIN_SCALE = 0.05
export const MAX_SCALE = 8

export const clampScale = (s: number) => Math.min(MAX_SCALE, Math.max(MIN_SCALE, s))

/** View that shows `rect` centred in the viewport with `padding` pixels around it. */
export function fitRect(rect: Rect, viewport: Size, padding = 24, maxScale = MAX_SCALE): View {
  const w = Math.max(rect.width, 1)
  const h = Math.max(rect.height, 1)
  const availW = Math.max(viewport.width - 2 * padding, 1)
  const availH = Math.max(viewport.height - 2 * padding, 1)
  const scale = clampScale(Math.min(availW / w, availH / h, maxScale))
  return {
    scale,
    tx: viewport.width / 2 - (rect.x + rect.width / 2) * scale,
    ty: viewport.height / 2 - (rect.y + rect.height / 2) * scale,
  }
}

/** Zooms by `factor` keeping the world point under `anchor` (screen coordinates) in place. */
export function zoomAt(view: View, factor: number, anchor: Point): View {
  const scale = clampScale(view.scale * factor)
  const k = scale / view.scale
  return { scale, tx: anchor.x - (anchor.x - view.tx) * k, ty: anchor.y - (anchor.y - view.ty) * k }
}

export function panBy(view: View, dx: number, dy: number): View {
  return { ...view, tx: view.tx + dx, ty: view.ty + dy }
}

/** Grows a rectangle around its centre to at least the given size (context around a small element). */
export function withContext(rect: Rect, minWidth: number, minHeight: number): Rect {
  const width = Math.max(rect.width, minWidth)
  const height = Math.max(rect.height, minHeight)
  return { x: rect.x + rect.width / 2 - width / 2, y: rect.y + rect.height / 2 - height / 2, width, height }
}

/** View that brings an element into focus: its box with some surroundings, not more than 3×. */
export function focusRect(rect: Rect, viewport: Size): View {
  return fitRect(withContext(rect, rect.width * 4, rect.height * 4), viewport, 32, 3)
}

export const toScreen = (view: View, p: Point): Point => ({ x: p.x * view.scale + view.tx, y: p.y * view.scale + view.ty })
export const toWorld = (view: View, p: Point): Point => ({ x: (p.x - view.tx) / view.scale, y: (p.y - view.ty) / view.scale })

// --- edges -------------------------------------------------------------------------------------

const center = (r: Rect): Point => ({ x: r.x + r.width / 2, y: r.y + r.height / 2 })

/** Point where the segment from the centre of the ellipse inscribed in `r` towards `toward` leaves it. */
export function clipToEllipse(r: Rect, toward: Point): Point {
  const c = center(r)
  const dx = toward.x - c.x
  const dy = toward.y - c.y
  const a = r.width / 2
  const b = r.height / 2
  if ((dx === 0 && dy === 0) || a <= 0 || b <= 0) return c
  const t = 1 / Math.sqrt((dx * dx) / (a * a) + (dy * dy) / (b * b))
  return t >= 1 ? toward : { x: c.x + dx * t, y: c.y + dy * t }
}

const isEllipse = (cell: DrawioCell | undefined) =>
  !!cell && (cell.baseStyle === 'ellipse' || cell.style.shape === 'ellipse' || cell.style.ellipse === '')

/** Clips an edge end at the outline of its terminal cell (ellipse or box). */
function clipAt(cell: DrawioCell | undefined, r: Rect, toward: Point): Point {
  return isEllipse(cell) ? clipToEllipse(r, toward) : clipToRect(r, toward)
}

/** Axis-aligned bounds of `r` rotated by `degrees` around its centre (draw.io `rotation`). */
export function rotatedBounds(r: Rect, degrees: number): Rect {
  const rad = (((degrees % 360) + 360) % 360) * (Math.PI / 180)
  if (!rad) return r
  // rounded so that quarter turns give exact boxes
  const cos = Math.abs(Math.round(Math.cos(rad) * 1e9) / 1e9)
  const sin = Math.abs(Math.round(Math.sin(rad) * 1e9) / 1e9)
  const width = r.width * cos + r.height * sin
  const height = r.width * sin + r.height * cos
  const c = center(r)
  return { x: c.x - width / 2, y: c.y - height / 2, width, height }
}

/** Point where the segment from the centre of `r` towards `toward` leaves the rectangle. */
export function clipToRect(r: Rect, toward: Point): Point {
  const c = center(r)
  const dx = toward.x - c.x
  const dy = toward.y - c.y
  if (dx === 0 && dy === 0) return c
  const hw = r.width / 2
  const hh = r.height / 2
  const tx = dx !== 0 ? hw / Math.abs(dx) : Infinity
  const ty = dy !== 0 ? hh / Math.abs(dy) : Infinity
  const t = Math.min(tx, ty, 1)
  return { x: c.x + dx * t, y: c.y + dy * t }
}

function overlap(a0: number, a1: number, b0: number, b1: number): [number, number] | null {
  const lo = Math.max(a0, b0)
  const hi = Math.min(a1, b1)
  return lo <= hi ? [lo, hi] : null
}

/**
 * Polyline of an edge in absolute coordinates. Straight: centre → waypoints → centre, clipped at
 * the boxes. Orthogonal (`edgeStyle=orthogonalEdgeStyle`/`elbowEdgeStyle`): segments are kept
 * horizontal/vertical; boxes that overlap in one axis get a straight line on the shared band.
 */
export function routeEdge(edge: DrawioCell, page: DrawioPage): Point[] | null {
  const srcCell = edge.source ? page.byId.get(edge.source) : undefined
  const tgtCell = edge.target ? page.byId.get(edge.target) : undefined
  const src = srcCell?.bounds ? rotatedBounds(srcCell.bounds, Number(srcCell.style.rotation) || 0) : undefined
  const tgt = tgtCell?.bounds ? rotatedBounds(tgtCell.bounds, Number(tgtCell.style.rotation) || 0) : undefined
  const g = edge.geometry
  const waypoints = g?.points ?? []
  const start = src ? center(src) : g?.sourcePoint
  const end = tgt ? center(tgt) : g?.targetPoint
  if (!start || !end) return null
  const orthogonal = /orthogonal|elbow/i.test(edge.style.edgeStyle ?? '')

  if (!orthogonal) {
    const pts = [start, ...waypoints, end]
    if (src) pts[0] = clipAt(srcCell, src, pts[1])
    if (tgt) pts[pts.length - 1] = clipAt(tgtCell, tgt, pts[pts.length - 2])
    return pts
  }

  if (!waypoints.length && src && tgt) {
    const yBand = overlap(src.y, src.y + src.height, tgt.y, tgt.y + tgt.height)
    if (yBand) {
      const y = (yBand[0] + yBand[1]) / 2
      return tgt.x >= src.x + src.width
        ? [{ x: src.x + src.width, y }, { x: tgt.x, y }]
        : [{ x: src.x, y }, { x: tgt.x + tgt.width, y }]
    }
    const xBand = overlap(src.x, src.x + src.width, tgt.x, tgt.x + tgt.width)
    if (xBand) {
      const x = (xBand[0] + xBand[1]) / 2
      return tgt.y >= src.y + src.height
        ? [{ x, y: src.y + src.height }, { x, y: tgt.y }]
        : [{ x, y: src.y }, { x, y: tgt.y + tgt.height }]
    }
  }

  // Elbows through the waypoints: horizontal first, then vertical.
  const raw = [start, ...waypoints, end]
  const pts: Point[] = [raw[0]]
  for (let i = 1; i < raw.length; i++) {
    const prev = pts[pts.length - 1]
    const p = raw[i]
    if (prev.x !== p.x && prev.y !== p.y) {
      // From a box: leave horizontally; into the target box: enter vertically when the first leg
      // would end inside it.
      pts.push({ x: p.x, y: prev.y })
    }
    pts.push(p)
  }
  if (src) pts[0] = clipAt(srcCell, src, pts[1])
  if (tgt) pts[pts.length - 1] = clipAt(tgtCell, tgt, pts[pts.length - 2])
  return dedupe(pts)
}

function dedupe(pts: Point[]): Point[] {
  return pts.filter((p, i) => i === 0 || p.x !== pts[i - 1].x || p.y !== pts[i - 1].y)
}

/** Arrow head polygon at the end of a polyline. */
export function arrowHead(from: Point, tip: Point, size: number): Point[] {
  const dx = tip.x - from.x
  const dy = tip.y - from.y
  const len = Math.hypot(dx, dy) || 1
  const ux = dx / len
  const uy = dy / len
  const bx = tip.x - ux * size
  const by = tip.y - uy * size
  const half = size * 0.5
  return [tip, { x: bx - uy * half, y: by + ux * half }, { x: bx + uy * half, y: by - ux * half }]
}

/** Bounds of a cell for zooming: vertex bounds, or the box around an edge's route. */
export function cellRect(cell: DrawioCell, page: DrawioPage): Rect | null {
  if (cell.bounds) return rotatedBounds(cell.bounds, Number(cell.style.rotation) || 0)
  if (cell.edge) {
    const pts = routeEdge(cell, page)
    if (!pts?.length) return null
    const xs = pts.map((p) => p.x)
    const ys = pts.map((p) => p.y)
    const x = Math.min(...xs)
    const y = Math.min(...ys)
    return { x, y, width: Math.max(...xs) - x, height: Math.max(...ys) - y }
  }
  return null
}

/** Union of rectangles (null when empty). */
export function unionRects(rects: (Rect | null | undefined)[]): Rect | null {
  let out: Rect | null = null
  for (const r of rects) {
    if (!r) continue
    if (!out) {
      out = { ...r }
      continue
    }
    const x = Math.min(out.x, r.x)
    const y = Math.min(out.y, r.y)
    out = { x, y, width: Math.max(out.x + out.width, r.x + r.width) - x, height: Math.max(out.y + out.height, r.y + r.height) - y }
  }
  return out
}

// --- labels ------------------------------------------------------------------------------------

/** Average glyph width of Helvetica relative to the font size – enough to wrap like draw.io. */
const GLYPH = 0.55

/** Word wrap for `whiteSpace=wrap` cells (draw.io wraps HTML labels at the cell width). */
export function wrapLines(lines: LabelLine[], width: number, fontSize: number): LabelLine[] {
  if (width <= 0) return lines
  const out: LabelLine[] = []
  for (const line of lines) {
    const max = Math.max(4, Math.floor(width / ((line.size ?? fontSize) * GLYPH)))
    let current = ''
    for (const word of line.text.split(' ')) {
      if (current && (current + ' ' + word).length > max) {
        out.push({ ...line, text: current })
        current = word
      } else {
        current = current ? `${current} ${word}` : word
      }
    }
    if (current) out.push({ ...line, text: current })
  }
  return out
}
