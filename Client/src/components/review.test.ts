// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { describe, expect, it } from 'vitest'
import type { PlantElement } from '../types'
import { diffPatch, marksOf, matchesQuery, parseBox } from './review'

const element: PlantElement = {
  key: 'XFP',
  cellId: 'XFP',
  classes: ['PressureSensor'],
  name: 'Druckwächter Abluftfilter',
  dataPoints: ['L26'],
  signals: ['DI'],
  status: 'check',
  container: 'grpAHU',
  pdf: null,
  pdfDataPoints: [],
  observes: 'XF',
  actuates: null,
}

const draft = {
  classes: 'PressureSensor',
  name: 'Druckwächter Abluftfilter',
  dataPoints: 'L26',
  signals: 'DI',
  status: 'check' as const,
  container: 'grpAHU',
  observes: 'XF',
  actuates: '',
  pdf: '',
}

describe('review', () => {
  it('sends only changed fields', () => {
    expect(diffPatch(element, draft)).toEqual({})
    expect(diffPatch(element, { ...draft, dataPoints: 'L27', status: 'ok' })).toEqual({ dataPoints: ['L27'], status: 'ok' })
    expect(diffPatch(element, { ...draft, classes: 'TemperatureSensor  HumiditySensor' })).toEqual({ classes: ['TemperatureSensor', 'HumiditySensor'] })
    expect(diffPatch(element, { ...draft, observes: '' })).toEqual({ observes: null })
    expect(diffPatch(element, { ...draft, signals: 'DI+DO+AO; 400 VAC' })).toEqual({ signals: ['DI+DO+AO', '400 VAC'] })
    expect(diffPatch(element, { ...draft, pdf: '10; 20; 30; 40' })).toEqual({ pdf: { page: 1, x: 10, y: 20, w: 30, h: 40 } })
  })

  it('filters by key, name, class and data point', () => {
    expect(matchesQuery(element, 'l26')).toBe(true)
    expect(matchesQuery(element, 'pressure')).toBe(true)
    expect(matchesQuery(element, 'wächter')).toBe(true)
    expect(matchesQuery(element, 'L27')).toBe(false)
  })

  it('marks open items and errors', () => {
    const marks = marksOf({
      elements: [element, { ...element, key: 'A', status: 'assumption' }, { ...element, key: 'B', status: 'ok' }],
      issues: [{ severity: 'error', code: 'x', message: 'm', elementKey: 'B' }],
    })
    expect(marks).toEqual({ XFP: 'error', A: 'warning', B: 'error' })
  })
})

describe('PDF box in the editor', () => {
  it('parses "x; y; w; h" and rejects incomplete input', () => {
    expect(parseBox('291.5; 487; 11; 35', 1)).toEqual({ page: 1, x: 291.5, y: 487, w: 11, h: 35 })
    expect(parseBox('1 2 3', 1)).toBeNull()
    expect(parseBox('1; 2; 0; 4', 1)).toBeNull()
  })
})
