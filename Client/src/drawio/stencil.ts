// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { inflateRaw } from 'pako'
import type { Rect } from './parse'

// draw.io stencils (`shape=stencil(<base64 raw deflate of the URI-encoded <shape> XML>)`) turned into
// SVG paths. Implements the part of the mxStencil language the symbol libraries use: background and
// foreground, path (move, line, quad, curve, arc, close), rect, roundrect, ellipse, fill / stroke /
// fillstroke, stroke and fill colour, stroke width, dashes, alpha, save/restore and text. As in
// mxStencil the background shape stays the current path until the first drawing operation of the
// foreground fills or strokes it.

export interface StencilShape {
  name: string
  w: number
  h: number
  aspect: 'variable' | 'fixed'
  background: Element | null
  foreground: Element | null
}

export interface StencilPath {
  kind: 'path'
  d: string
  fill: string
  stroke: string
  strokeWidth: number
  dash?: string
  opacity?: number
  lineJoin?: string
  lineCap?: string
}

export interface StencilText {
  kind: 'text'
  x: number
  y: number
  text: string
  anchor: 'start' | 'middle' | 'end'
  baseline: 'hanging' | 'middle' | 'auto'
  fontSize: number
  color: string
}

export type StencilPart = StencilPath | StencilText

export interface StencilStyle {
  fillColor?: string
  strokeColor?: string
  strokeWidth?: number
  fontColor?: string
  fontSize?: number
  flipH?: boolean
  flipV?: boolean
}

const cache = new Map<string, StencilShape | null>()

/** Decodes the argument of `shape=stencil(…)`; null when it is not a stencil. Cached per string. */
export function decodeStencil(encoded: string): StencilShape | null {
  if (cache.has(encoded)) return cache.get(encoded) ?? null
  let shape: StencilShape | null = null
  try {
    let xml = encoded.trim()
    if (!xml.startsWith('<')) {
      const binary = atob(xml)
      const bytes = new Uint8Array(binary.length)
      for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i)
      xml = inflateRaw(bytes, { toText: true })
      try {
        xml = decodeURIComponent(xml)
      } catch {
        /* not URI encoded */
      }
    }
    const root = new DOMParser().parseFromString(xml, 'application/xml').documentElement
    if (root && root.tagName === 'shape') {
      const child = (name: string) => Array.from(root.children).find((c) => c.tagName === name) ?? null
      shape = {
        name: root.getAttribute('name') ?? '',
        w: Number(root.getAttribute('w')) || 1,
        h: Number(root.getAttribute('h')) || 1,
        aspect: root.getAttribute('aspect') === 'fixed' ? 'fixed' : 'variable',
        background: child('background'),
        foreground: child('foreground'),
      }
    }
  } catch {
    shape = null
  }
  cache.set(encoded, shape)
  return shape
}

/** The `stencil(…)` argument of a style's shape value, or null. */
export function stencilArgument(shapeStyle: string | undefined): string | null {
  const m = /^stencil\((.*)\)$/s.exec(shapeStyle ?? '')
  return m ? m[1] : null
}

interface State {
  fill: string
  stroke: string
  strokeWidth: number
  dash?: string
  dashed: boolean
  opacity?: number
  lineJoin?: string
  lineCap?: string
  fontColor: string
  fontSize: number
}

const n = (el: Element, name: string) => Number(el.getAttribute(name)) || 0
const fmt = (v: number) => Math.round(v * 100) / 100

/** SVG parts of a stencil drawn into `rect` (absolute coordinates). */
export function renderStencil(shape: StencilShape, rect: Rect, style: StencilStyle = {}): StencilPart[] {
  let sx = rect.width / shape.w
  let sy = rect.height / shape.h
  let ox = rect.x
  let oy = rect.y
  if (shape.aspect === 'fixed') {
    const s = Math.min(sx, sy)
    ox += (rect.width - shape.w * s) / 2
    oy += (rect.height - shape.h * s) / 2
    sx = sy = s
  }
  const X = (x: number) => fmt(ox + (style.flipH ? shape.w - x : x) * sx)
  const Y = (y: number) => fmt(oy + (style.flipV ? shape.h - y : y) * sy)

  const parts: StencilPart[] = []
  const stack: State[] = []
  let state: State = {
    fill: style.fillColor ?? '#ffffff',
    stroke: style.strokeColor ?? '#000000',
    strokeWidth: style.strokeWidth ?? 1,
    dashed: false,
    fontColor: style.fontColor ?? '#000000',
    fontSize: style.fontSize ?? 11,
  }
  let path = ''
  /** The background outline is pending until the foreground fills/strokes it or starts a shape. */
  let backgroundPending = false

  const emit = (fill: boolean, stroke: boolean) => {
    if (!path) return
    parts.push({
      kind: 'path',
      d: path,
      fill: fill ? state.fill : 'none',
      stroke: stroke ? state.stroke : 'none',
      strokeWidth: state.strokeWidth,
      dash: state.dashed ? (state.dash ?? '3 3') : undefined,
      opacity: state.opacity,
      lineJoin: state.lineJoin,
      lineCap: state.lineCap,
    })
    path = ''
    backgroundPending = false
  }
  const startShape = () => {
    if (backgroundPending) emit(true, true)
  }

  const ellipsePath = (x: number, y: number, w: number, h: number) => {
    const rx = fmt((w * sx) / 2)
    const ry = fmt((h * sy) / 2)
    const cy = Y(y + h / 2)
    const left = X(style.flipH ? x + w : x)
    const right = X(style.flipH ? x : x + w)
    return `M${left} ${cy}A${rx} ${ry} 0 1 0 ${right} ${cy}A${rx} ${ry} 0 1 0 ${left} ${cy}Z`
  }

  const rectPath = (x: number, y: number, w: number, h: number, arc = 0) => {
    const x0 = Math.min(X(x), X(x + w))
    const x1 = Math.max(X(x), X(x + w))
    const y0 = Math.min(Y(y), Y(y + h))
    const y1 = Math.max(Y(y), Y(y + h))
    if (!arc) return `M${x0} ${y0}H${x1}V${y1}H${x0}Z`
    const r = fmt(Math.min(x1 - x0, y1 - y0) * arc)
    return `M${x0 + r} ${y0}H${x1 - r}A${r} ${r} 0 0 1 ${x1} ${y0 + r}V${y1 - r}A${r} ${r} 0 0 1 ${x1 - r} ${y1}H${x0 + r}A${r} ${r} 0 0 1 ${x0} ${y1 - r}V${y0 + r}A${r} ${r} 0 0 1 ${x0 + r} ${y0}Z`
  }

  const pathOf = (el: Element) => {
    let d = ''
    for (const c of Array.from(el.children)) {
      switch (c.tagName) {
        case 'move':
          d += `M${X(n(c, 'x'))} ${Y(n(c, 'y'))}`
          break
        case 'line':
          d += `L${X(n(c, 'x'))} ${Y(n(c, 'y'))}`
          break
        case 'quad':
          d += `Q${X(n(c, 'x1'))} ${Y(n(c, 'y1'))} ${X(n(c, 'x2'))} ${Y(n(c, 'y2'))}`
          break
        case 'curve':
          d += `C${X(n(c, 'x1'))} ${Y(n(c, 'y1'))} ${X(n(c, 'x2'))} ${Y(n(c, 'y2'))} ${X(n(c, 'x3'))} ${Y(n(c, 'y3'))}`
          break
        case 'arc': {
          const sweep = n(c, 'sweep-flag') ? 1 : 0
          // a mirrored drawing turns the arc the other way
          const flipped = (style.flipH ? 1 : 0) ^ (style.flipV ? 1 : 0)
          d += `A${fmt(n(c, 'rx') * sx)} ${fmt(n(c, 'ry') * sy)} ${n(c, 'x-axis-rotation')} ${n(c, 'large-arc-flag') ? 1 : 0} ${flipped ? 1 - sweep : sweep} ${X(n(c, 'x'))} ${Y(n(c, 'y'))}`
          break
        }
        case 'close':
          d += 'Z'
          break
      }
    }
    return d
  }

  const draw = (el: Element) => {
    for (const c of Array.from(el.children)) {
      switch (c.tagName) {
        case 'path':
          startShape()
          path += pathOf(c)
          break
        case 'rect':
          startShape()
          path += rectPath(n(c, 'x'), n(c, 'y'), n(c, 'w'), n(c, 'h'))
          break
        case 'roundrect':
          startShape()
          path += rectPath(n(c, 'x'), n(c, 'y'), n(c, 'w'), n(c, 'h'), Math.min(0.5, (Number(c.getAttribute('arcsize')) || 15) / 100))
          break
        case 'ellipse':
          startShape()
          path += ellipsePath(n(c, 'x'), n(c, 'y'), n(c, 'w'), n(c, 'h'))
          break
        case 'fill':
          emit(true, false)
          break
        case 'stroke':
          emit(false, true)
          break
        case 'fillstroke':
          emit(true, true)
          break
        case 'strokecolor':
          state.stroke = c.getAttribute('color') ?? state.stroke
          break
        case 'fillcolor':
          state.fill = c.getAttribute('color') ?? state.fill
          break
        case 'fontcolor':
          state.fontColor = c.getAttribute('color') ?? state.fontColor
          break
        case 'fontsize':
          state.fontSize = Number(c.getAttribute('size')) || state.fontSize
          break
        case 'strokewidth': {
          const w = Number(c.getAttribute('width'))
          if (Number.isFinite(w)) state.strokeWidth = c.getAttribute('fixed') === '1' ? w : w * Math.min(sx, sy)
          break
        }
        case 'dashed':
          state.dashed = c.getAttribute('dashed') === '1'
          break
        case 'dashpattern':
          state.dash = (c.getAttribute('pattern') ?? '').trim() || undefined
          break
        case 'alpha':
        case 'fillalpha':
        case 'strokealpha':
          state.opacity = Number(c.getAttribute('alpha'))
          break
        case 'linejoin':
          state.lineJoin = c.getAttribute('join') ?? undefined
          break
        case 'linecap':
          state.lineCap = c.getAttribute('cap') ?? undefined
          break
        case 'save':
          stack.push({ ...state })
          break
        case 'restore':
          state = stack.pop() ?? state
          break
        case 'text': {
          const align = c.getAttribute('align') ?? 'center'
          const valign = c.getAttribute('valign') ?? 'middle'
          parts.push({
            kind: 'text',
            x: X(n(c, 'x')),
            y: Y(n(c, 'y')),
            text: c.getAttribute('str') ?? '',
            anchor: align === 'left' ? 'start' : align === 'right' ? 'end' : 'middle',
            baseline: valign === 'top' ? 'hanging' : valign === 'bottom' ? 'auto' : 'middle',
            fontSize: state.fontSize * Math.min(sx, sy),
            color: state.fontColor,
          })
          break
        }
      }
    }
  }

  if (shape.background) {
    draw(shape.background)
    backgroundPending = !!path
  }
  if (shape.foreground) {
    draw(shape.foreground)
  } else {
    emit(true, true)
  }
  // A background that no foreground operation consumed is filled and stroked.
  emit(true, true)
  return parts
}
