// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { plainMessage, ruleLabel } from '../shared/labels'
import type { Issue, PlantModel, ShaclViolation, ValidationResult } from '../types'
import type { Step } from './review'

/** One line of the check result, in plain words; what the check said exactly sits in `detail`. */
export interface Finding {
  severity: 'error' | 'warning' | 'info'
  text: string
  elementKey?: string | null
  /** The step that resolves it, for findings without element (location, data points only in the PDF). */
  step?: Step
  detail?: { message: string; shape?: string; path?: string | null; focus?: string }
}

/** Issue codes of the service (and the mock) that a step resolves. */
const STEP_OF_CODE: Record<string, Step> = {
  'location-missing': 'location',
  'location.missing': 'location',
  'usecase-missing': 'location',
  'usecase-not-assigned': 'location',
  'open-datapoint': 'review',
  'pdf.onlyInPdf': 'review',
}

const ORDER: Record<Finding['severity'], number> = { error: 0, warning: 1, info: 2 }

/** Checks of the app and the 223P rules (SHACL) as findings, errors first: errors block, the rest are hints. */
export function findingsOf(result: Pick<ValidationResult, 'issues' | 'violations'>, plant: Pick<PlantModel, 'elements'>): Finding[] {
  const nameOf = (key?: string | null) => (key ? plant.elements.find((e) => e.key === key)?.name : undefined)
  const issue = (i: Issue): Finding => ({ severity: i.severity, text: plainMessage(i.message), elementKey: i.elementKey, step: STEP_OF_CODE[i.code] })
  const violation = (v: ShaclViolation): Finding => {
    const who = nameOf(v.elementKey) ?? v.nodeName ?? 'Ein Element'
    const blocks = v.severity === 'error'
    return {
      severity: blocks ? 'error' : v.severity === 'warning' ? 'warning' : 'info',
      text: blocks ? `${who}: ${ruleLabel(v.path)}` : `${who}: Hinweis aus den Anlagenregeln`,
      elementKey: v.elementKey,
      detail: { message: v.message, shape: v.shape, path: v.path, focus: v.focusNode },
    }
  }
  return [...result.issues.map(issue), ...result.violations.map(violation)].sort((a, b) => ORDER[a.severity] - ORDER[b.severity])
}
