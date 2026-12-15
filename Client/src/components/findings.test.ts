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
import { findingsOf } from './findings'

const sensor: PlantElement = {
  key: 'TF11',
  cellId: 'TF11',
  classes: ['TemperatureSensor', 'HumiditySensor'],
  name: 'TF n. Kühler oben',
  dataPoints: ['L11'],
  signals: ['AI'],
  status: 'ok',
  pdfDataPoints: [],
}

describe('findings of the checks', () => {
  it('puts blocking findings first, in plain words, with the step or element that resolves them', () => {
    const findings = findingsOf(
      {
        issues: [
          { severity: 'info', code: 'ignored-datapoint', message: 'Datenpunkt SV17 steht im PDF und wird bewusst ignoriert.' },
          { severity: 'error', code: 'location-missing', message: 'Die Anlage ist noch nicht verortet (Gebäude, Geschoss oder Raum wählen).' },
          { severity: 'error', code: 'to-check', message: "'TF n. Kühler oben' ist als fachlich zu prüfen markiert (E2).", elementKey: 'TF11' },
        ],
        violations: [
          {
            elementKey: 'TF11',
            focusNode: 'urn:node:1',
            shape: 's223:Sensor',
            path: 's223:hasObservationLocation',
            message: 'Less than 1 values on s223:hasObservationLocation',
            severity: 'error',
          },
          { elementKey: null, nodeName: 'L22 Mittelwert', focusNode: 'urn:node:2', shape: 's223:ObservableProperty', message: 'An ObservableProperty is usually…', severity: 'warning' },
        ],
      },
      { elements: [sensor] },
    )

    expect(findings.map((f) => [f.severity, f.text])).toEqual([
      ['error', 'Die Anlage ist noch nicht verortet (Gebäude, Geschoss oder Raum wählen).'],
      ['error', "'TF n. Kühler oben' ist als fachlich zu prüfen markiert."],
      ['error', 'TF n. Kühler oben: Messort fehlt oder ist nicht eindeutig'],
      ['warning', 'L22 Mittelwert: Hinweis aus den Anlagenregeln'],
      ['info', 'Datenpunkt SV17 steht im PDF und wird bewusst ignoriert.'],
    ])
    expect(findings[0].step).toBe('location')
    expect(findings[1].elementKey).toBe('TF11')
    // The English text of the 223P shape stays available, but only in the details.
    expect(findings[2].detail?.message).toBe('Less than 1 values on s223:hasObservationLocation')
  })
})
