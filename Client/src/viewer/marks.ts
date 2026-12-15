// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { ElementStatus } from '../types'

/** How an element is marked in both views (status, validation result). */
export type Mark = 'error' | 'warning' | 'excluded' | 'ok'

export const MARK_COLORS: Record<Mark, string> = {
  error: '#dc2626',
  warning: '#d97706',
  excluded: '#9ca3af',
  ok: '#16a34a',
}

/** Default marks from the review status: open items red, assumptions amber, excluded grey. */
export function markOfStatus(status: ElementStatus): Mark | null {
  switch (status) {
    case 'check':
    case 'unclassified':
      return 'error'
    case 'assumption':
      return 'warning'
    case 'excluded':
      return 'excluded'
    default:
      return null
  }
}

export const STATUS_LABELS: Record<ElementStatus, string> = {
  ok: 'OK',
  assumption: 'Annahme',
  check: 'Zu prüfen',
  unclassified: 'Unklassifiziert',
  excluded: 'Ausgeschlossen',
}

export const STATUS_BADGE: Record<ElementStatus, string> = {
  ok: 'bg-green-100 text-green-800',
  assumption: 'bg-amber-100 text-amber-800',
  check: 'bg-red-100 text-red-800',
  unclassified: 'bg-red-100 text-red-800',
  excluded: 'bg-gray-100 text-gray-600',
}

/** Elements that block writing (UC-9 E1/E2). */
export const isOpenItem = (status: ElementStatus) => status === 'check' || status === 'unclassified'
