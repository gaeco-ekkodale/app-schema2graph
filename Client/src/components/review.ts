// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { ElementPatch, ElementStatus, PdfBox, PlantElement, PlantModel, PlantStatus } from '../types'
import { markOfStatus, type Mark } from '../viewer/marks'

// Pure helpers of the review screens (kept apart from the components for fast refresh and tests).

/** The steps of a plant (?step=): review, location, checks and writing, BACtwin link. */
export type Step = 'review' | 'location' | 'write' | 'bactwin'

export const splitList = (v: string, sep: RegExp = /[;,\s]+/) =>
  v
    .split(sep)
    .map((s) => s.trim())
    .filter(Boolean)

const sameList = (a: string[], b: string[]) => a.length === b.length && a.every((v, i) => v === b[i])

/** Fields of the form as text. */
export interface Draft {
  classes: string
  name: string
  dataPoints: string
  signals: string
  status: ElementStatus
  container: string
  observes: string
  actuates: string
  /** Source box in the PDF as "x; y; w; h" (PDF points, origin top left); page stays. */
  pdf: string
}

const fmtBox = (b?: PdfBox | null) => (b ? [b.x, b.y, b.w, b.h].map((v) => Math.round(v * 10) / 10).join('; ') : '')

/** "x; y; w; h" -> box on the page of the element; null when not four non-negative numbers (w, h > 0). */
export function parseBox(text: string, page: number): PdfBox | null {
  const n = text.split(/[;,\s]+/).filter(Boolean).map(Number)
  if (n.length !== 4 || n.some((v) => !Number.isFinite(v) || v < 0) || n[2] <= 0 || n[3] <= 0) return null
  return { page, x: n[0], y: n[1], w: n[2], h: n[3] }
}

export const draftOf = (e: PlantElement): Draft => ({
  classes: e.classes.join(' '),
  name: e.name,
  dataPoints: e.dataPoints.join('; '),
  signals: e.signals.join('; '),
  status: e.status,
  container: e.container ?? '',
  observes: e.observes ?? '',
  actuates: e.actuates ?? '',
  pdf: fmtBox(e.pdf),
})

/** Only the fields that differ from the element (PATCH sends changes only). */
export function diffPatch(e: PlantElement, d: Draft): ElementPatch {
  const patch: ElementPatch = {}
  const classes = splitList(d.classes, /\s+/)
  if (!sameList(classes, e.classes)) patch.classes = classes
  if (d.name.trim() !== e.name) patch.name = d.name.trim()
  const dps = splitList(d.dataPoints, /[;,]+/)
  if (!sameList(dps, e.dataPoints)) patch.dataPoints = dps
  const signals = splitList(d.signals, /;+/)
  if (!sameList(signals, e.signals)) patch.signals = signals
  if (d.status !== e.status) patch.status = d.status
  if ((d.container || null) !== (e.container ?? null)) patch.container = d.container || null
  if ((d.observes || null) !== (e.observes ?? null)) patch.observes = d.observes || null
  if ((d.actuates || null) !== (e.actuates ?? null)) patch.actuates = d.actuates || null
  if (d.pdf.trim() !== fmtBox(e.pdf)) {
    // empty field: back to the box the app located (drops a correction)
    if (!d.pdf.trim()) patch.pdf = null
    else {
      const box = parseBox(d.pdf, e.pdf?.page ?? 1)
      if (box) patch.pdf = box
    }
  }
  return patch
}

/** Matches the filter text against key, name, classes and data point ids. */
export function matchesQuery(e: PlantElement, q: string): boolean {
  if (!q) return true
  const needle = q.toLowerCase()
  return [e.key, e.name, ...e.classes, ...e.dataPoints].some((v) => v.toLowerCase().includes(needle))
}

/** Status of a plant in plain words: in review, ready to write, in the building graph. */
export const PLANT_STATUS: Record<PlantStatus, [string, string]> = {
  draft: ['In Prüfung', 'bg-gray-100 text-gray-700'],
  ready: ['Bereit zum Schreiben', 'bg-primary/10 text-primary'],
  written: ['Im Gebäudegraph', 'bg-green-100 text-green-800'],
  failed: ['Fehler', 'bg-red-100 text-red-800'],
}

/** Marks for both views: errors of the checks first, then the review status. */
export function marksOf(plant: Pick<PlantModel, 'elements' | 'issues'>): Record<string, Mark> {
  const marks: Record<string, Mark> = {}
  for (const e of plant.elements) {
    const m = markOfStatus(e.status)
    if (m) marks[e.key] = m
  }
  for (const i of plant.issues) {
    if (!i.elementKey) continue
    if (i.severity === 'error') marks[i.elementKey] = 'error'
    else if (i.severity === 'warning' && !marks[i.elementKey]) marks[i.elementKey] = 'warning'
  }
  return marks
}

