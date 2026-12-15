// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { DataPointBox, PdfBox } from '../types'

// Source positions of the s2g/1 profile: `page,x,y,w,h` in PDF points, origin top left of the
// unrotated page (pdfplumber / pdf.js viewport convention).

/** `s2g_pdf` → box; null when missing or malformed. */
export function parsePdfBox(value: string | null | undefined): PdfBox | null {
  if (!value) return null
  const parts = value.split(',').map((p) => Number(p.trim()))
  if (parts.length !== 5 || parts.some((n) => !Number.isFinite(n))) return null
  const [page, x, y, w, h] = parts
  if (page < 1 || w < 0 || h < 0) return null
  return { page: Math.round(page), x, y, w, h }
}

/** `s2g_pdfDataPoints` = `L25:1,x,y,w,h;L1:1,…` → boxes per data point id. */
export function parseDataPointBoxes(value: string | null | undefined): DataPointBox[] {
  if (!value) return []
  const result: DataPointBox[] = []
  for (const part of value.split(';')) {
    const colon = part.indexOf(':')
    if (colon <= 0) continue
    const box = parsePdfBox(part.slice(colon + 1))
    if (box) result.push({ id: part.slice(0, colon).trim(), box })
  }
  return result
}

/** Size of the unrotated page in PDF points. */
export interface PageSize {
  width: number
  height: number
}

/** A rectangle in CSS pixels of the rendered (possibly rotated) page. */
export interface ViewRect {
  left: number
  top: number
  width: number
  height: number
}

/**
 * Box (unrotated page, top left, points) → rectangle on the page as pdf.js renders it with
 * `rotation` (0/90/180/270, clockwise) and `scale`.
 */
export function boxToView(box: PdfBox, page: PageSize, rotation: number, scale: number): ViewRect {
  const r = ((rotation % 360) + 360) % 360
  let left: number
  let top: number
  let width = box.w
  let height = box.h
  switch (r) {
    case 90:
      left = page.height - box.y - box.h
      top = box.x
      width = box.h
      height = box.w
      break
    case 180:
      left = page.width - box.x - box.w
      top = page.height - box.y - box.h
      break
    case 270:
      left = box.y
      top = page.width - box.x - box.w
      width = box.h
      height = box.w
      break
    default:
      left = box.x
      top = box.y
  }
  return { left: left * scale, top: top * scale, width: width * scale, height: height * scale }
}

/** Smallest box around several boxes (element box + its data point labels). */
export function unionBoxes(boxes: PdfBox[]): PdfBox | null {
  if (!boxes.length) return null
  const x0 = Math.min(...boxes.map((b) => b.x))
  const y0 = Math.min(...boxes.map((b) => b.y))
  const x1 = Math.max(...boxes.map((b) => b.x + b.w))
  const y1 = Math.max(...boxes.map((b) => b.y + b.h))
  return { page: boxes[0].page, x: x0, y: y0, w: x1 - x0, h: y1 - y0 }
}
