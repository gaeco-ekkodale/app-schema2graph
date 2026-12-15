// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ApiError } from '../api/client'
import type { PlantElement, PlantLocation, PlantModel, PlantRelation, WritePlan } from '../types'

// Plain German for the screens: names of the 223P classes, element categories, the key facts of a
// plant, locations and error texts. The technical names stay available under "Technische Details".

/** German names of the 223P classes the app writes (ontology/s223-selection.json) and of the drawio classes. */
const CLASS_LABELS: Record<string, string> = {
  Plant: 'Anlage',
  AirHandlingUnit: 'Lüftungsanlage',
  System: 'Teilanlage',
  PhysicalSpace: 'Luftanschluss',
  Filter: 'Filter',
  HeatingCoil: 'Erhitzer',
  CoolingCoil: 'Kühlregister',
  Humidifier: 'Befeuchter',
  Damper: 'Klappe',
  Fan: 'Ventilator',
  Pump: 'Pumpe',
  VariableFrequencyDrive: 'Frequenzumrichter',
  ElectricityBreaker: 'Trennschalter',
  Junction: 'Verzweigung',
  Actuator: 'Stellantrieb',
  TemperatureSensor: 'Temperatursensor',
  HumiditySensor: 'Feuchtesensor',
  PressureSensor: 'Drucksensor',
  ParticulateSensor: 'Partikelsensor',
  VirtualProperty: 'Berechneter Wert',
  InletConnectionPoint: 'Eintritt',
  OutletConnectionPoint: 'Austritt',
  Duct: 'Luftkanal',
  Pipe: 'Rohrleitung',
  Conductor: 'Stromleitung',
  QuantifiableObservableProperty: 'Messwert',
  EnumeratedObservableProperty: 'Zustandsmeldung',
  QuantifiableActuatableProperty: 'Stellwert',
  EnumeratedActuatableProperty: 'Schaltbefehl',
}

/** Local name of a class: "http://data.ashrae.org/standard223#Damper" or "s223:Damper" -> "Damper". */
export const localName = (cls: string) => cls.trim().split(/[#/:]/).pop() ?? cls

/** German name of one class; an unknown class keeps its 223P name. */
export function classLabel(cls: string): string {
  const name = localName(cls)
  return CLASS_LABELS[name] ?? name
}

/**
 * What an element is, in German: "Klappe", "Temperatur- und Feuchtesensor" (one sensor per measured
 * quantity, BR-04), "Symbol nicht erkannt" for an unclassified symbol.
 */
export function typeLabel(e: Pick<PlantElement, 'classes' | 'status'>): string {
  if (e.status === 'unclassified' || !e.classes.length) return 'Symbol nicht erkannt'
  const labels = e.classes.map(classLabel)
  if (labels.length > 1 && labels.every((l) => l.endsWith('sensor'))) {
    const parts = labels.map((l) => l.slice(0, -'sensor'.length))
    return `${parts.slice(0, -1).map((p) => `${p}-`).join(', ')} und ${parts[parts.length - 1]}sensor`
  }
  return labels.join(' + ')
}

export type ElementCategory = 'plant' | 'equipment' | 'sensor' | 'actuator' | 'junction' | 'terminal' | 'value' | 'unknown'

/** Singular and plural per category, in the order of the filters. */
export const CATEGORY_LABELS: Record<ElementCategory, [string, string]> = {
  equipment: ['Komponente', 'Komponenten'],
  sensor: ['Sensor', 'Sensoren'],
  actuator: ['Aktor', 'Aktoren'],
  junction: ['Verzweigung', 'Verzweigungen'],
  terminal: ['Luftanschluss', 'Luftanschlüsse'],
  value: ['Berechneter Wert', 'Berechnete Werte'],
  plant: ['Anlage', 'Anlage'],
  unknown: ['Nicht erkannt', 'Nicht erkannt'],
}

/** Category of an element from its classes (the kind of the service is not the same in every version). */
export function categoryOf(e: Pick<PlantElement, 'classes' | 'status'>): ElementCategory {
  const c = e.classes.map(localName)
  if (!c.length || e.status === 'unclassified') return 'unknown'
  if (c.some((x) => x === 'Plant' || x === 'System' || x === 'AirHandlingUnit')) return 'plant'
  if (c.includes('PhysicalSpace')) return 'terminal'
  if (c.includes('VirtualProperty')) return 'value'
  if (c.every((x) => x.endsWith('Sensor'))) return 'sensor'
  if (c.includes('Actuator')) return 'actuator'
  if (c.includes('Junction')) return 'junction'
  return 'equipment'
}

/** Data point ids of the PDF without element that are still open (the ignored ones are settled). */
export function openPdfIds(plant: Pick<PlantModel, 'pdfCheck' | 'ignoredDataPoints'>): string[] {
  const ignored = new Set(plant.ignoredDataPoints ?? [])
  return (plant.pdfCheck?.missingInModel ?? []).filter((id) => !ignored.has(id))
}

export interface PlantFacts {
  equipment: number
  sensors: number
  actuators: number
  /** Connections along the air path (s223:cnx of the medium air). */
  airConnections: number
  /** Data point ids of the PDF that sit at an element of the model. */
  assignedDataPoints: number
  dataPointsInPdf: number
  /** Ids of the PDF deliberately left out of the plant. */
  ignoredDataPoints: number
  assumptions: number
}

const isAir = (r: PlantRelation) => r.rel === 'cnx' && !/electric|water/i.test(r.medium ?? '')

/** The key facts of the intermediate model for the cards above the review (open items: openItemCount of the service). */
export function plantFacts(plant: Pick<PlantModel, 'elements' | 'relations' | 'pdfCheck' | 'ignoredDataPoints'>): PlantFacts {
  const active = plant.elements.filter((e) => e.status !== 'excluded')
  const count = (c: ElementCategory) => active.filter((e) => categoryOf(e) === c).length
  const inPdf = plant.pdfCheck?.dataPointIdsInPdf ?? []
  const used = new Set(active.flatMap((e) => e.dataPoints))
  return {
    equipment: count('equipment'),
    sensors: count('sensor'),
    actuators: count('actuator'),
    airConnections: plant.relations.filter(isAir).length,
    assignedDataPoints: inPdf.filter((id) => used.has(id)).length,
    dataPointsInPdf: inPdf.length,
    ignoredDataPoints: (plant.ignoredDataPoints ?? []).length,
    assumptions: active.filter((e) => e.status === 'assumption').length,
  }
}

/** Elements before and after an element along the air path (s223:cnx in flow direction). */
export function airPathOf(relations: PlantRelation[], key: string): { before: string[]; after: string[] } {
  const air = relations.filter(isAir)
  return {
    before: air.filter((r) => r.to === key).map((r) => r.from),
    after: air.filter((r) => r.from === key).map((r) => r.to),
  }
}

const LOCATION_KINDS: Record<string, string> = {
  IfcSpace: 'Raum',
  IfcBuildingStorey: 'Geschoss',
  IfcBuilding: 'Gebäude',
  IfcSite: 'Grundstück',
}

/** "Raum", "Geschoss", "Gebäude" - from the kind of the service (local IFC class name) or the class IRI. */
export function locationKind(loc: Pick<PlantLocation, 'kind' | 'classificationIdentifier'>): string {
  const kind = loc.kind?.trim() || localName(loc.classificationIdentifier ?? '')
  return LOCATION_KINDS[kind] ?? (kind.startsWith('Ifc') ? 'Ort' : kind || 'Ort')
}

/** "Raum U.01 Technikzentrale"; without a name only the kind. */
export function locationLabel(loc: Pick<PlantLocation, 'kind' | 'classificationIdentifier' | 'name'>): string {
  const kind = locationKind(loc)
  const name = loc.name?.trim()
  if (!name) return kind
  // Tree labels of spaces already start with the kind ("Raum 2.14").
  return name.toLowerCase().startsWith(kind.toLowerCase()) ? name : `${kind} ${name}`
}

/** Messages of the checks without the internal codes: "… markiert (E2)." -> "… markiert.". */
export const plainMessage = (message: string) =>
  message
    .replace(/\s*\((?:E\d+|s2g_\w+)\)/g, '')
    .replace(/\s+([.:])/g, '$1')
    .trim()

/** What the 223P rule checks, for the most frequent paths of a SHACL result. */
const PATH_LABELS: Record<string, string> = {
  hasObservationLocation: 'Messort fehlt oder ist nicht eindeutig',
  observes: 'gemessene Größe fehlt',
  hasProperty: 'Datenpunkt fehlt',
  actuates: 'gestelltes Element fehlt',
  hasPhysicalLocation: 'Ort fehlt',
  cnx: 'Verbindung im Luftweg fehlt',
  connectedTo: 'Verbindung im Luftweg fehlt',
  connectedThrough: 'Verbindung im Luftweg fehlt',
  hasMedium: 'Medium der Verbindung fehlt',
  hasExternalReference: 'Datenpunkt-Referenz fehlt',
  contains: 'Bestandteil passt nicht',
}

/** Plain text of a SHACL result: "Messort fehlt oder ist nicht eindeutig"; the raw message goes into the details. */
export function ruleLabel(path?: string | null): string {
  return (path && PATH_LABELS[localName(path)]) || 'Anlagenregel nicht erfüllt'
}

export interface PlanSummary {
  created: number
  changed: number
  deleted: number
  relations: number
  unchanged: number
}

/** Counts of the planned write: the service sends them; the mock only sends the events. */
export function planSummary(plan: WritePlan): PlanSummary {
  const count = (type: string) => plan.events.filter((e) => e.type === type).length
  return {
    created: plan.nodesCreated ?? count('node.upserted'),
    changed: plan.nodesChanged ?? 0,
    deleted: plan.nodesDeleted ?? count('node.deleted'),
    relations: (plan.relationsCreated ?? count('relation.upserted')) + (plan.relationsDeleted ?? count('relation.deleted')),
    unchanged: plan.unchanged,
  }
}

/**
 * An error for people: the service's own (German) text for a 4xx, plain words for a missing
 * connection, a missing sign-in or a fault of the service; the original goes into `detail`.
 */
export function errorText(error: unknown): { text: string; detail?: string } {
  if (error instanceof ApiError) {
    const raw = error.message
    if (error.status === 401) return { text: 'Die Anmeldung ist abgelaufen. Bitte die Seite neu laden.', detail: raw }
    if (error.status === 403) return { text: 'Dafür fehlt die Berechtigung. Bitte die Administration ansprechen.', detail: raw }
    if (error.status >= 500) return { text: 'Der Dienst Schema2Graph hat einen Fehler gemeldet. Bitte erneut versuchen.', detail: `HTTP ${error.status}: ${raw}` }
    if (error.status === 404 && /^HTTP \d+$/.test(raw)) return { text: 'Nicht gefunden.', detail: raw }
    return /^HTTP \d+$/.test(raw) ? { text: 'Die Anfrage wurde abgelehnt.', detail: raw } : { text: plainMessage(raw) }
  }
  // fetch rejects with a TypeError when the service cannot be reached at all.
  if (error instanceof TypeError) return { text: 'Der Dienst Schema2Graph ist nicht erreichbar. Bitte die Verbindung prüfen und erneut versuchen.', detail: error.message }
  return { text: error instanceof Error ? error.message : String(error) }
}

/** "1 Datenpunkt" / "3 Datenpunkte". */
export const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
