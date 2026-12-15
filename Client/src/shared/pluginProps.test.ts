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
import { selectionOf } from './pluginProps'

const PUMP = 'http://data.ashrae.org/standard223#Pump'

describe('selectionOf', () => {
  it('selects the primary node with its class, so the host finds the viewer "Schema"', () => {
    expect(selectionOf({ nodeId: 'n1', classification: PUMP })).toEqual({ nodeId: 'n1', classification: PUMP })
  })

  it('leaves the classification out when the element has none', () => {
    expect(selectionOf({ nodeId: 'n1', classification: null })).toEqual({ nodeId: 'n1' })
  })

  it('selects nothing for an element without node (excluded) or no element', () => {
    expect(selectionOf({ nodeId: null, classification: PUMP })).toBeNull()
    expect(selectionOf(undefined)).toBeNull()
  })
})
