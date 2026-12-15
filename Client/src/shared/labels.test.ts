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
import { ApiError } from '../api/client'
import type { PlantElement, PlantModel } from '../types'
import {
  airPathOf,
  categoryOf,
  classLabel,
  errorText,
  locationKind,
  locationLabel,
  openPdfIds,
  plainMessage,
  planSummary,
  plantFacts,
  plural,
  ruleLabel,
  typeLabel,
} from './labels'

const el = (key: string, classes: string[], status: PlantElement['status'] = 'ok', dataPoints: string[] = []): PlantElement => ({
  key,
  cellId: key,
  classes,
  name: key,
  dataPoints,
  signals: [],
  status,
  pdfDataPoints: [],
})

describe('class and type labels', () => {
  it('names 223P classes in German, from IRI, prefixed or local name', () => {
    expect(classLabel('Damper')).toBe('Klappe')
    expect(classLabel('http://data.ashrae.org/standard223#HeatingCoil')).toBe('Erhitzer')
    expect(classLabel('s223:VariableFrequencyDrive')).toBe('Frequenzumrichter')
    expect(classLabel('SomethingNew')).toBe('SomethingNew')
  })

  it('joins the sensors of one symbol to one word', () => {
    expect(typeLabel(el('TF1', ['TemperatureSensor', 'HumiditySensor']))).toBe('Temperatur- und Feuchtesensor')
    expect(typeLabel(el('X', ['TemperatureSensor', 'HumiditySensor', 'PressureSensor']))).toBe('Temperatur-, Feuchte- und Drucksensor')
    expect(typeLabel(el('AK', ['Damper']))).toBe('Klappe')
    expect(typeLabel(el('?', ['Damper'], 'unclassified'))).toBe('Symbol nicht erkannt')
    expect(typeLabel(el('?', []))).toBe('Symbol nicht erkannt')
  })

  it('sorts elements into categories by their classes', () => {
    expect(categoryOf(el('plant', ['Plant']))).toBe('plant')
    expect(categoryOf(el('ODA', ['PhysicalSpace'], 'assumption'))).toBe('terminal')
    expect(categoryOf(el('TF1', ['TemperatureSensor', 'HumiditySensor']))).toBe('sensor')
    expect(categoryOf(el('M1', ['Actuator']))).toBe('actuator')
    expect(categoryOf(el('J', ['Junction']))).toBe('junction')
    expect(categoryOf(el('L22', ['VirtualProperty']))).toBe('value')
    expect(categoryOf(el('AK', ['Damper']))).toBe('equipment')
    expect(categoryOf(el('U', ['Damper'], 'unclassified'))).toBe('unknown')
  })
})

describe('key facts of a plant', () => {
  const plant: Pick<PlantModel, 'elements' | 'relations' | 'pdfCheck' | 'ignoredDataPoints'> = {
    elements: [
      el('plant', ['Plant']),
      el('AK', ['Damper']),
      el('M', ['Actuator'], 'ok', ['L49']),
      el('TF1', ['TemperatureSensor', 'HumiditySensor'], 'assumption', ['L1']),
      el('XFP', ['PressureSensor'], 'check', ['L26']),
      el('LEG', ['Damper'], 'excluded', ['L99']),
    ],
    relations: [
      { cellId: 'e1', rel: 'cnx', medium: 'Air', from: 'ODA', to: 'AK' },
      { cellId: 'e2', rel: 'cnx', medium: 'Air', from: 'AK', to: 'F' },
      { cellId: 'e3', rel: 'cnx', medium: 'Electricity', from: 'FU', to: 'AK' },
      { cellId: 'e4', rel: 'observes', from: 'TF1', to: 'AK' },
    ],
    pdfCheck: { vectorText: true, pageCount: 1, dataPointIdsInPdf: ['L1', 'L26', 'L49', 'SV3', 'SV17'], missingInPdf: [], missingInModel: ['SV3', 'SV17'] },
    ignoredDataPoints: ['SV17'],
  }

  it('counts components, sensors, data points and open items', () => {
    expect(plantFacts(plant)).toEqual({
      equipment: 1,
      sensors: 2,
      actuators: 1,
      airConnections: 2,
      assignedDataPoints: 3,
      dataPointsInPdf: 5,
      ignoredDataPoints: 1,
      assumptions: 1,
    })
    // SV17 is ignored, SV3 still open
    expect(openPdfIds(plant)).toEqual(['SV3'])
  })

  it('finds the neighbours along the air path, without the power supply', () => {
    expect(airPathOf(plant.relations, 'AK')).toEqual({ before: ['ODA'], after: ['F'] })
  })
})

describe('locations', () => {
  it('names the kind from the service (IFC class) or the mock (German)', () => {
    expect(locationKind({ kind: 'IfcSpace', classificationIdentifier: '' })).toBe('Raum')
    expect(locationKind({ kind: null, classificationIdentifier: 'https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/IfcBuildingStorey' })).toBe('Geschoss')
    expect(locationKind({ kind: 'Gebäude', classificationIdentifier: '' })).toBe('Gebäude')
  })

  it('reads as "Raum U.01 Technikzentrale" without doubling the kind', () => {
    expect(locationLabel({ kind: 'IfcSpace', classificationIdentifier: '', name: 'U.01 Technikzentrale' })).toBe('Raum U.01 Technikzentrale')
    expect(locationLabel({ kind: 'Raum', classificationIdentifier: '', name: 'Raum 2.14' })).toBe('Raum 2.14')
    expect(locationLabel({ kind: 'IfcBuilding', classificationIdentifier: '', name: null })).toBe('Gebäude')
  })
})

describe('messages for people', () => {
  it('drops the internal codes of the checks', () => {
    expect(plainMessage("'Druckwächter' ist als fachlich zu prüfen markiert (E2).")).toBe("'Druckwächter' ist als fachlich zu prüfen markiert.")
    expect(plainMessage("'AK' hat keine Quellposition im PDF (s2g_pdf).")).toBe("'AK' hat keine Quellposition im PDF.")
    expect(plainMessage("'X' ist nicht klassifiziert (E1): Symbol fehlt")).toBe("'X' ist nicht klassifiziert: Symbol fehlt")
  })

  it('says what a 223P rule checks for the frequent paths', () => {
    expect(ruleLabel('s223:hasObservationLocation')).toBe('Messort fehlt oder ist nicht eindeutig')
    expect(ruleLabel('http://data.ashrae.org/standard223#cnx')).toBe('Verbindung im Luftweg fehlt')
    expect(ruleLabel(null)).toBe('Anlagenregel nicht erfüllt')
  })

  it('keeps German service texts and explains faults without internals', () => {
    expect(errorText(new ApiError(422, { detail: 'Standort muss ein IFC-Gebäude sein.' }))).toEqual({ text: 'Standort muss ein IFC-Gebäude sein.' })
    expect(errorText(new ApiError(500, 'NullReferenceException'))).toEqual({
      text: 'Der Dienst Schema2Graph hat einen Fehler gemeldet. Bitte erneut versuchen.',
      detail: 'HTTP 500: NullReferenceException',
    })
    expect(errorText(new ApiError(403, undefined)).text).toBe('Dafür fehlt die Berechtigung. Bitte die Administration ansprechen.')
    expect(errorText(new ApiError(404, undefined))).toEqual({ text: 'Nicht gefunden.', detail: 'HTTP 404' })
    expect(errorText(new TypeError('Failed to fetch'))).toEqual({
      text: 'Der Dienst Schema2Graph ist nicht erreichbar. Bitte die Verbindung prüfen und erneut versuchen.',
      detail: 'Failed to fetch',
    })
    expect(errorText('Die Anlage gibt es nicht mehr.')).toEqual({ text: 'Die Anlage gibt es nicht mehr.' })
  })
})

describe('planned write', () => {
  it('takes the counts of the service', () => {
    expect(planSummary({ events: [], unchanged: 3, nodesCreated: 256, nodesChanged: 2, nodesDeleted: 1, relationsCreated: 640, relationsDeleted: 7 })).toEqual({
      created: 256,
      changed: 2,
      deleted: 1,
      relations: 647,
      unchanged: 3,
    })
  })

  it('counts the events when the counts are missing (mock)', () => {
    expect(
      planSummary({
        events: [{ type: 'node.upserted' }, { type: 'node.upserted' }, { type: 'relation.upserted' }, { type: 'node.deleted' }],
        unchanged: 0,
      }),
    ).toEqual({ created: 2, changed: 0, deleted: 1, relations: 1, unchanged: 0 })
  })

  it('counts in German', () => {
    expect(plural(1, 'Datenpunkt', 'Datenpunkte')).toBe('1 Datenpunkt')
    expect(plural(2, 'Datenpunkt', 'Datenpunkte')).toBe('2 Datenpunkte')
  })
})
