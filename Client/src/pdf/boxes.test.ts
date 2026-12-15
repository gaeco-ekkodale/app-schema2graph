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
import { boxToView, parseDataPointBoxes, parsePdfBox, unionBoxes } from './boxes'

describe('PDF source positions', () => {
  it('parses s2g_pdf', () => {
    expect(parsePdfBox('1,45.1,224.6,13.2,54.0')).toEqual({ page: 1, x: 45.1, y: 224.6, w: 13.2, h: 54 })
    expect(parsePdfBox('')).toBeNull()
    expect(parsePdfBox('1,2,3')).toBeNull()
    expect(parsePdfBox('0,1,1,1,1')).toBeNull()
    expect(parsePdfBox('1,a,1,1,1')).toBeNull()
  })

  it('parses s2g_pdfDataPoints', () => {
    expect(parseDataPointBoxes('L46:1,752.0,547.0,8.0,15.0;SV3:1,761.0,546.0,8.0,18.0')).toEqual([
      { id: 'L46', box: { page: 1, x: 752, y: 547, w: 8, h: 15 } },
      { id: 'SV3', box: { page: 1, x: 761, y: 546, w: 8, h: 18 } },
    ])
    expect(parseDataPointBoxes('broken;L1:1,1,1,1,1')).toHaveLength(1)
  })

  const page = { width: 1190.52, height: 841.92 }
  const box = { page: 1, x: 100, y: 50, w: 20, h: 10 }

  it('maps a box to the unrotated page, scaled', () => {
    expect(boxToView(box, page, 0, 2)).toEqual({ left: 200, top: 100, width: 40, height: 20 })
  })

  it('maps a box to a rotated page (pdf.js clockwise rotation)', () => {
    expect(boxToView(box, page, 90, 1)).toEqual({ left: 841.92 - 60, top: 100, width: 10, height: 20 })
    const r180 = boxToView(box, page, 180, 1)
    expect(r180.left).toBeCloseTo(1190.52 - 120)
    expect(r180.top).toBeCloseTo(841.92 - 60)
    const r270 = boxToView(box, page, 270, 1)
    expect(r270.left).toBe(50)
    expect(r270.top).toBeCloseTo(1190.52 - 120)
    expect(boxToView(box, page, -90, 1)).toEqual(r270)
  })

  it('unites boxes', () => {
    expect(unionBoxes([box, { page: 1, x: 90, y: 70, w: 5, h: 5 }])).toEqual({ page: 1, x: 90, y: 50, w: 30, h: 25 })
    expect(unionBoxes([])).toBeNull()
  })
})
