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

// Read-only parser for draw.io files (mxfile), for display only. Handles plain and compressed
// <diagram> content and cells wrapped in <object>/<UserObject> (draw.io "Edit Data"). The client
// never interprets a schematic: the mapping schematic -> 223P runs in the service
// (docs/developer/06-mapping.md).

export interface Point {
  x: number
  y: number
}

export interface Rect {
  x: number
  y: number
  width: number
  height: number
}

export interface CellGeometry extends Rect {
  relative: boolean
  points: Point[]
  sourcePoint?: Point
  targetPoint?: Point
}

export interface DrawioCell {
  id: string
  parent?: string
  vertex: boolean
  edge: boolean
  source?: string
  target?: string
  /** Style as key/value; flags without value (e.g. `ellipse`, `text`) map to ''. */
  style: Record<string, string>
  /** The first style token when it has no value: the shape name (`ellipse`, `text`, …). */
  baseStyle?: string
  /** Label as stored (may contain HTML). */
  label: string
  /** Label as plain text, lines separated by \n. Never rendered as HTML. */
  text: string
  /** Label lines with the formatting the renderer uses (bold, size, colour, italic). */
  lines: LabelLine[]
  geometry?: CellGeometry
  /** Attributes of the wrapping <object>/<UserObject> (draw.io "Edit Data"). */
  attrs: Record<string, string>
  /** Absolute bounds of a vertex (parent offsets applied). */
  bounds?: Rect
}

export interface LabelLine {
  text: string
  bold?: boolean
  italic?: boolean
  /** Font size in px from the label's HTML (`font-size:8px`, `<font size>`), else the cell's. */
  size?: number
  color?: string
}

export interface DrawioPage {
  id: string
  name: string
  cells: DrawioCell[]
  byId: Map<string, DrawioCell>
  /** Bounding box of all vertices and edge points. */
  bounds: Rect
}

export interface DrawioFile {
  attrs: Record<string, string>
  pages: DrawioPage[]
}

export function parseStyle(style: string | null | undefined): { style: Record<string, string>; baseStyle?: string } {
  const result: Record<string, string> = {}
  let baseStyle: string | undefined
  ;(style ?? '').split(';').forEach((token, i) => {
    const t = token.trim()
    if (!t) return
    const eq = t.indexOf('=')
    if (eq < 0) {
      result[t] = ''
      if (i === 0) baseStyle = t
    } else {
      result[t.slice(0, eq)] = t.slice(eq + 1)
    }
  })
  return { style: result, baseStyle }
}

/** HTML label → plain text with line breaks. Uses DOMParser only to decode, nothing is rendered. */
export function labelToText(label: string, html: boolean): string {
  if (!label) return ''
  if (!html) return label
  const marked = label
    .replace(/<br\s*\/?>/gi, '\n')
    .replace(/<\/(div|p|li|h\d)>/gi, '\n')
  const doc = new DOMParser().parseFromString(`<body>${marked}</body>`, 'text/html')
  return (doc.body.textContent ?? '')
    .split('\n')
    .map((l) => l.replace(/\s+/g, ' ').trim())
    .filter(Boolean)
    .join('\n')
}

const FONT_SIZES = [0, 10, 13, 16, 18, 24, 32, 48] // <font size="1..7">

/**
 * HTML label → lines with formatting. Walks the parsed HTML (never inserted into the page) and
 * keeps bold/italic, font size and colour per line – the first formatting of a line wins.
 */
export function labelToLines(label: string, html: boolean): LabelLine[] {
  if (!label) return []
  if (!html) return label.split('\n').map((text) => ({ text }))
  const doc = new DOMParser().parseFromString(`<body>${label}</body>`, 'text/html')
  const lines: LabelLine[] = []
  let current: LabelLine = { text: '' }
  const flush = () => {
    current.text = current.text.replace(/\s+/g, ' ').trim()
    if (current.text) lines.push(current)
    current = { text: '' }
  }
  type Fmt = Omit<LabelLine, 'text'>
  const walk = (node: Node, fmt: Fmt) => {
    if (node.nodeType === 3) {
      const t = node.textContent ?? ''
      if (t.trim() && !current.text.trim()) Object.assign(current, fmt)
      current.text += t
      return
    }
    if (node.nodeType !== 1) return
    const el = node as Element
    const tag = el.tagName.toLowerCase()
    if (tag === 'br') return flush()
    const next: Fmt = { ...fmt }
    if (tag === 'b' || tag === 'strong') next.bold = true
    if (tag === 'i' || tag === 'em') next.italic = true
    const style = el.getAttribute('style') ?? ''
    const px = /font-size:\s*([\d.]+)px/i.exec(style)
    if (px) next.size = Number(px[1])
    const sizeAttr = Number(el.getAttribute('size'))
    if (tag === 'font' && sizeAttr >= 1 && sizeAttr <= 7) next.size = FONT_SIZES[sizeAttr]
    const color = el.getAttribute('color') ?? /(?:^|;)\s*color:\s*([^;]+)/i.exec(style)?.[1]
    if (color) next.color = color.trim()
    if (/font-weight:\s*(bold|[6-9]00)/i.test(style)) next.bold = true
    const block = ['div', 'p', 'li', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6'].includes(tag)
    if (block && current.text.trim()) flush()
    el.childNodes.forEach((c) => walk(c, next))
    if (block) flush()
  }
  doc.body.childNodes.forEach((c) => walk(c, {}))
  flush()
  return lines
}

/** Content of a compressed <diagram>: base64 → raw deflate → URI-encoded XML. */
export function decompressDiagram(content: string): string {
  const binary = atob(content.trim())
  const bytes = new Uint8Array(binary.length)
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i)
  const inflated = inflateRaw(bytes, { toText: true })
  try {
    return decodeURIComponent(inflated)
  } catch {
    return inflated
  }
}

const num = (v: string | null | undefined, fallback = 0) => {
  const n = v == null || v === '' ? NaN : Number(v)
  return Number.isFinite(n) ? n : fallback
}

function readGeometry(el: Element | null): CellGeometry | undefined {
  if (!el) return undefined
  const points: Point[] = []
  let sourcePoint: Point | undefined
  let targetPoint: Point | undefined
  for (const child of Array.from(el.children)) {
    if (child.tagName === 'Array' && child.getAttribute('as') === 'points') {
      for (const p of Array.from(child.children)) {
        if (p.tagName === 'mxPoint') points.push({ x: num(p.getAttribute('x')), y: num(p.getAttribute('y')) })
      }
    } else if (child.tagName === 'mxPoint') {
      const p = { x: num(child.getAttribute('x')), y: num(child.getAttribute('y')) }
      if (child.getAttribute('as') === 'sourcePoint') sourcePoint = p
      if (child.getAttribute('as') === 'targetPoint') targetPoint = p
    }
  }
  return {
    x: num(el.getAttribute('x')),
    y: num(el.getAttribute('y')),
    width: num(el.getAttribute('width')),
    height: num(el.getAttribute('height')),
    relative: el.getAttribute('relative') === '1',
    points,
    sourcePoint,
    targetPoint,
  }
}

function readCell(node: Element): DrawioCell | null {
  let attrs: Record<string, string> = {}
  let cellEl: Element | null = node
  let id = node.getAttribute('id') ?? ''
  let label = node.getAttribute('value') ?? ''

  if (node.tagName === 'object' || node.tagName === 'UserObject') {
    attrs = Object.fromEntries(Array.from(node.attributes).map((a) => [a.name, a.value]))
    label = node.getAttribute('label') ?? ''
    cellEl = Array.from(node.children).find((c) => c.tagName === 'mxCell') ?? null
    if (!cellEl) return null
    id = node.getAttribute('id') ?? cellEl.getAttribute('id') ?? ''
    delete attrs.id
    delete attrs.label
  } else if (node.tagName !== 'mxCell') {
    return null
  }

  const { style, baseStyle } = parseStyle(cellEl.getAttribute('style'))
  const geometry = readGeometry(Array.from(cellEl.children).find((c) => c.tagName === 'mxGeometry') ?? null)
  return {
    id,
    parent: cellEl.getAttribute('parent') ?? undefined,
    vertex: cellEl.getAttribute('vertex') === '1',
    edge: cellEl.getAttribute('edge') === '1',
    source: cellEl.getAttribute('source') ?? undefined,
    target: cellEl.getAttribute('target') ?? undefined,
    style,
    baseStyle,
    label,
    text: labelToText(label, style.html === '1'),
    lines: labelToLines(label, style.html === '1'),
    geometry,
    attrs,
  }
}

function emptyRect(): Rect {
  return { x: 0, y: 0, width: 0, height: 0 }
}

function unionRect(a: Rect | null, b: Rect): Rect {
  if (!a) return { ...b }
  const x = Math.min(a.x, b.x)
  const y = Math.min(a.y, b.y)
  return {
    x,
    y,
    width: Math.max(a.x + a.width, b.x + b.width) - x,
    height: Math.max(a.y + a.height, b.y + b.height) - y,
  }
}

/** Absolute vertex bounds: geometry relative to the parent vertex (groups, containers). */
function resolveBounds(cells: DrawioCell[], byId: Map<string, DrawioCell>) {
  const resolve = (cell: DrawioCell, depth: number): Rect | undefined => {
    if (cell.bounds) return cell.bounds
    if (!cell.vertex || !cell.geometry || depth > 50) return undefined
    const g = cell.geometry
    const parent = cell.parent ? byId.get(cell.parent) : undefined
    const offset = parent && parent.vertex ? resolve(parent, depth + 1) : undefined
    cell.bounds = { x: g.x + (offset?.x ?? 0), y: g.y + (offset?.y ?? 0), width: g.width, height: g.height }
    return cell.bounds
  }
  cells.forEach((c) => resolve(c, 0))
}

function readPage(diagram: Element): DrawioPage {
  let model = Array.from(diagram.children).find((c) => c.tagName === 'mxGraphModel') ?? null
  if (!model) {
    const content = diagram.textContent?.trim()
    if (content) {
      const xml = decompressDiagram(content)
      model = new DOMParser().parseFromString(xml, 'application/xml').documentElement
    }
  }
  const root = model ? Array.from(model.children).find((c) => c.tagName === 'root') : undefined
  const cells = root ? (Array.from(root.children).map(readCell).filter(Boolean) as DrawioCell[]) : []
  const byId = new Map(cells.map((c) => [c.id, c]))
  resolveBounds(cells, byId)

  let bounds: Rect | null = null
  for (const c of cells) {
    if (c.bounds && (c.bounds.width > 0 || c.bounds.height > 0)) bounds = unionRect(bounds, c.bounds)
    if (c.edge && c.geometry) {
      for (const p of c.geometry.points) bounds = unionRect(bounds, { x: p.x, y: p.y, width: 0, height: 0 })
    }
  }
  return {
    id: diagram.getAttribute('id') ?? '',
    name: diagram.getAttribute('name') ?? '',
    cells,
    byId,
    bounds: bounds ?? emptyRect(),
  }
}

/** Parses a draw.io file (also a bare <mxGraphModel>). Throws on XML that is not draw.io. */
export function parseDrawio(xml: string): DrawioFile {
  const doc = new DOMParser().parseFromString(xml, 'application/xml')
  const error = doc.getElementsByTagName('parsererror')[0]
  if (error) throw new Error(`Keine gültige drawio-Datei: ${error.textContent?.trim().split('\n')[0] ?? 'XML-Fehler'}`)
  const top = doc.documentElement
  if (top.tagName === 'mxGraphModel') {
    const wrapper = doc.createElement('diagram')
    wrapper.appendChild(top.cloneNode(true))
    return { attrs: {}, pages: [readPage(wrapper)] }
  }
  if (top.tagName !== 'mxfile') throw new Error(`Keine drawio-Datei (Wurzelelement <${top.tagName}>)`)
  const attrs = Object.fromEntries(Array.from(top.attributes).map((a) => [a.name, a.value]))
  const pages = Array.from(top.children)
    .filter((c) => c.tagName === 'diagram')
    .map(readPage)
  if (!pages.length) throw new Error('Die drawio-Datei enthält keine Seite.')
  return { attrs, pages }
}

/** The page the app shows: the first one (the service interprets the same page). */
export function selectPage(file: DrawioFile): DrawioPage {
  return file.pages[0]
}
