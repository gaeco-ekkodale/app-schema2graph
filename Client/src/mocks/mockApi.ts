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
import type { Backend, UploadInput } from '../api/schema2graph'
import { parseDrawio } from '../drawio/parse'
import { isOpenItem } from '../viewer/marks'
import type {
  BactwinCandidate,
  BactwinMatch,
  Building,
  BuildingTree,
  ElementPatch,
  Issue,
  PdfCheck,
  PlannedEvent,
  PlantElement,
  PlantModel,
  PlantRelation,
  PlantSummary,
  SchemaMapping,
  ShaclViolation,
  UseCase,
  ValidationResult,
  ViewerElement,
} from '../types'

// In-browser fake of the Schema2Graph service for `npm run dev:mock` (VITE_USE_MOCK=true). The client
// does not interpret schematics (that is the service's job), so the mock serves plant G318 as the
// service interpreted it: public/mock/model.snapshot.json (written by the server tests from
// testdata/g318), with public/mock/expected.json as fallback while no snapshot is there. The drawio is
// the normal schematic (g318.drawio = gaeco:DIAG-006), the PDF the original. State lives in memory.

interface MockPlant {
  summary: PlantSummary
  xml: string
  pdf: ArrayBuffer
  elements: PlantElement[]
  relations: PlantRelation[]
  pdfCheck: PdfCheck
  ignored: string[]
  ignoredNote: string | null
  overrides: Map<string, ElementPatch>
  location: PlantModel['location']
  useCaseId: string | null
  write: NonNullable<PlantModel['write']>
  written: Set<string>
  bactwinLinks: Map<string, string>
}

interface Base {
  name: string
  elements: PlantElement[]
  relations: PlantRelation[]
  pdfCheck: PdfCheck
}

const plants = new Map<string, MockPlant>()
let seeded: Promise<void> | null = null
let g318: { xml: string; base: Base } | null = null

const delay = (ms = 120) => new Promise((r) => setTimeout(r, ms))
const now = () => new Date().toISOString()
const nodeIdOf = (plantKey: string, key: string, suffix?: string) => `mock-${plantKey}-${key}${suffix ? `-${suffix}` : ''}`

const USE_CASE: UseCase = { id: '413e3104-521f-4326-b138-398d2c77cb0c', name: '2-Building' }
const BUILDING_ID = 'mock-ibpdi-building-hq'
const IFC_BUILDING_ID = 'mock-ifc-building-hq'

const BUILDINGS: Building[] = [
  {
    id: BUILDING_ID,
    name: 'ekkodale Headquarter',
    buildingCode: 'HQ0001',
    classificationIdentifier: 'https://ibpdi.datacat.org/class/Building',
    classification: 'Building',
    hasModel: true,
    ifcBuildings: [{ id: IFC_BUILDING_ID, name: 'Hauptgebäude', ifcGlobalId: '2O2Fr$t4X7Zf8NOew3FLOH' }],
  },
]

const TREE: BuildingTree = {
  id: BUILDING_ID,
  name: 'ekkodale Headquarter',
  classificationIdentifier: 'https://ibpdi.datacat.org/class/Building',
  ifcBuildings: BUILDINGS[0].ifcBuildings,
  storeys: [
    {
      id: 'mock-storey-u1',
      name: 'UG',
      ifcGlobalId: null,
      spaces: [
        { id: 'mock-space-tz1', name: 'U.01 Technikzentrale', ifcGlobalId: null },
        { id: 'mock-space-u02', name: 'U.02 Lager', ifcGlobalId: null },
      ],
    },
    { id: 'mock-storey-eg', name: 'EG', ifcGlobalId: null, spaces: [{ id: 'mock-space-e01', name: 'E.01 Labor', ifcGlobalId: null }] },
  ],
}

const IFC = 'https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/'
const LOCATION_NAMES = new Map<string, { name: string; classificationIdentifier: string; kind: string }>([
  [IFC_BUILDING_ID, { name: 'Hauptgebäude', classificationIdentifier: `${IFC}IfcBuilding`, kind: 'Gebäude' }],
  ...TREE.storeys.map((s) => [s.id, { name: s.name ?? '', classificationIdentifier: `${IFC}IfcBuildingStorey`, kind: 'Geschoss' }] as const),
  ...TREE.storeys.flatMap((s) => s.spaces.map((sp) => [sp.id, { name: sp.name ?? '', classificationIdentifier: `${IFC}IfcSpace`, kind: 'Raum' }] as const)),
])

/** BACtwin data points of the mock building: some match exactly, L11 twice (ambiguous). */
const BACTWIN: BactwinCandidate[] = [
  ...['L1', 'L2', 'L3', 'L4', 'L5', 'L6', 'L7', 'L14', 'L15', 'L16', 'L17'].map((dp, i) => ({
    nodeId: `mock-bactwin-${dp}`,
    name: `HQ0001_U00001_R0001_4_RLT01_${dp}`,
    bas: `HQ0001_U00001_R0001_4_RLT01_TF${String(i + 1).padStart(2, '0')}_MW01`,
    description: `G318 ${dp} Temperatur`,
  })),
  { nodeId: 'mock-bactwin-L11a', name: 'HQ0001_U00001_R0001_4_RLT01_L11', bas: 'HQ0001…_TF20_MW01', description: 'G318 L11 oben' },
  { nodeId: 'mock-bactwin-L11b', name: 'HQ0001_U00001_R0001_4_RLT01_KUE_L11', bas: 'HQ0001…_TF21_MW01', description: 'L11 Kühler' },
  { nodeId: 'mock-bactwin-other', name: 'HQ0001_U00001_R0001_4_HZG01_VL01', bas: 'HQ0001…_HZG01', description: 'Heizung Vorlauf' },
]

async function fetchMock(file: string): Promise<Response> {
  const res = await fetch(`${import.meta.env.BASE_URL ?? '/'}mock/${file}`)
  if (!res.ok) throw new Error(`Mock-Datei ${file} fehlt (HTTP ${res.status})`)
  return res
}

async function fetchOptional(file: string): Promise<Response | null> {
  try {
    const res = await fetch(`${import.meta.env.BASE_URL ?? '/'}mock/${file}`)
    // Vite answers an unknown path with index.html: only JSON counts.
    return res.ok && (res.headers.get('content-type') ?? '').includes('json') ? res : null
  } catch {
    return null
  }
}

// --- expected.json (fallback) ------------------------------------------------------------------

interface Expected {
  plantKey: string
  dataPointIdsInPdf: string[]
  missingInModel: string[]
  elements: {
    key: string
    classes: string[]
    name: string
    dataPoints: string[]
    signals: string[]
    status: PlantElement['status']
    pdf?: { page: number; x: number; y: number; w: number; h: number }
  }[]
  edges: { rel: string; medium: string | null; from: string; to: string }[]
}

/** The interpretation as the tests expect it – used until the server snapshot is in public/mock. */
export function baseFromExpected(e: Expected): Base {
  const observes = new Map(e.edges.filter((r) => r.rel === 'observes').map((r) => [r.from, r.to]))
  const actuates = new Map(e.edges.filter((r) => r.rel === 'actuates').map((r) => [r.from, r.to]))
  const elements: PlantElement[] = e.elements.map((el) => ({
    key: el.key,
    cellId: el.key,
    classes: el.classes,
    name: el.name,
    dataPoints: el.dataPoints,
    signals: el.signals,
    status: el.status,
    pdf: el.pdf ?? null,
    pdfDataPoints: [],
    observes: observes.get(el.key) ?? null,
    actuates: actuates.get(el.key) ?? null,
    rule: 'expected.json',
  }))
  const relations: PlantRelation[] = e.edges.map((r, i) => ({
    cellId: `expected-${i}`,
    rel: (r.rel === 'contains' ? 'contains' : r.rel) as PlantRelation['rel'],
    medium: r.medium,
    from: r.from,
    to: r.to,
  }))
  return {
    name: `RLT-Anlage ${e.plantKey}`,
    elements,
    relations,
    pdfCheck: {
      vectorText: true,
      pageCount: 1,
      dataPointIdsInPdf: e.dataPointIdsInPdf,
      missingInPdf: [],
      missingInModel: e.missingInModel,
    },
  }
}

/** A PlantModel of the service (GET /plants/{id}) as base: overrides are reapplied by the mock. */
export function baseFromSnapshot(m: PlantModel): Base {
  return {
    name: m.name,
    elements: m.elements.map((e) => ({ ...e, overridden: [] })),
    relations: m.relations,
    pdfCheck: m.pdfCheck ?? { vectorText: true, pageCount: 1, dataPointIdsInPdf: [], missingInPdf: [], missingInModel: [] },
  }
}

function addPlant(plantKey: string, xml: string, pdf: ArrayBuffer, base: Base, pdfFileName: string, drawioFileName: string, id = `mock-${plantKey}`): MockPlant {
  const plant: MockPlant = {
    summary: {
      id,
      plantKey,
      name: base.name,
      status: 'draft',
      createdAt: now(),
      pdfFileName,
      drawioFileName,
      elementCount: base.elements.length,
      openItemCount: 0,
    },
    xml,
    pdf,
    elements: base.elements,
    relations: base.relations,
    pdfCheck: base.pdfCheck,
    ignored: [],
    ignoredNote: null,
    overrides: new Map(),
    location: null,
    useCaseId: null,
    write: { status: 'none', events: 0, pending: 0, conflicts: 0, nodeCount: 0, confirmedNodes: 0 },
    written: new Set(),
    bactwinLinks: new Map(),
  }
  plants.set(id, plant)
  refreshSummary(plant)
  return plant
}

function seed(): Promise<void> {
  seeded ??= (async () => {
    const [xml, pdf, snapshot] = await Promise.all([
      fetchMock('g318.drawio').then((r) => r.text()),
      fetchMock('3_1_1_Lueftungsschema.pdf').then((r) => r.arrayBuffer()),
      fetchOptional('model.snapshot.json').then((r) => (r ? (r.json() as Promise<PlantModel>) : null)),
    ])
    const base = snapshot ? baseFromSnapshot(snapshot) : baseFromExpected((await fetchMock('expected.json').then((r) => r.json())) as Expected)
    g318 = { xml, base }
    addPlant('G318', xml, pdf, base, '3_1_1_Lueftungsschema.pdf', 'g318.drawio')
  })()
  return seeded
}

function plantOf(id: string): MockPlant {
  const p = plants.get(id)
  if (!p) throw new ApiError(404, `Import ${id} nicht gefunden.`)
  return p
}

function elementsOf(p: MockPlant): PlantElement[] {
  return p.elements.map((e) => {
    const o = p.overrides.get(e.key) ?? {}
    const merged: PlantElement = {
      ...e,
      classes: o.classes ?? e.classes,
      name: o.name ?? e.name,
      dataPoints: o.dataPoints ?? e.dataPoints,
      signals: o.signals ?? e.signals,
      status: o.status ?? e.status,
      container: o.container !== undefined ? o.container : (e.container ?? null),
      observes: o.observes !== undefined ? o.observes : (e.observes ?? null),
      actuates: o.actuates !== undefined ? o.actuates : (e.actuates ?? null),
      pdf: o.pdf ?? e.pdf ?? null,
      overridden: Object.keys(o),
    }
    if (merged.status !== 'excluded') {
      merged.nodeId = e.nodeId ?? nodeIdOf(p.summary.plantKey, e.key)
      merged.nodeIds = e.nodeIds?.length ? e.nodeIds : merged.classes.length > 1 ? merged.classes.map((c) => nodeIdOf(p.summary.plantKey, e.key, c)) : [merged.nodeId]
      merged.classification = (o.classes ? null : e.classification) ?? (merged.classes[0] ? `http://data.ashrae.org/standard223#${merged.classes[0]}` : null)
    } else {
      merged.nodeId = null
      merged.nodeIds = []
      merged.classification = null
    }
    return merged
  })
}

/** Ids of the PDF that are neither on an element nor ignored. */
function onlyInPdf(p: MockPlant, elements: PlantElement[]): string[] {
  const used = new Set(elements.flatMap((e) => e.dataPoints))
  const ignored = new Set(p.ignored)
  return p.pdfCheck.dataPointIdsInPdf.filter((id) => !used.has(id) && !ignored.has(id))
}

function pdfCheckOf(p: MockPlant, elements: PlantElement[]): PdfCheck {
  const inPdf = new Set(p.pdfCheck.dataPointIdsInPdf)
  return {
    ...p.pdfCheck,
    missingInPdf: [...new Set(elements.flatMap((e) => e.dataPoints))].filter((id) => !inPdf.has(id)),
    missingInModel: onlyInPdf(p, elements),
  }
}

function issuesOf(p: MockPlant, elements: PlantElement[]): Issue[] {
  const issues: Issue[] = []
  for (const e of elements) {
    if (isOpenItem(e.status))
      issues.push({
        severity: 'error',
        code: e.status === 'check' ? 'open.check' : 'open.unclassified',
        message: e.status === 'check' ? `${e.name}: fachlich zu prüfen${e.note ? ` – ${e.note}` : ''}` : `${e.name}: Symbol nicht klassifiziert`,
        elementKey: e.key,
      })
    else if (e.status === 'assumption') issues.push({ severity: 'info', code: 'assumption', message: `${e.name}: 223P-Klasse als Annahme`, elementKey: e.key })
  }
  for (const id of onlyInPdf(p, elements))
    issues.push({ severity: 'error', code: 'pdf.onlyInPdf', message: `Datenpunkt ${id} steht im PDF, aber an keinem Element: zuordnen oder ignorieren.`, field: id })
  if (!p.location) issues.push({ severity: 'error', code: 'location.missing', message: 'Die Anlage ist noch nicht verortet (Gebäude, Geschoss oder Raum wählen).' })
  return issues
}

const openCount = (p: MockPlant, elements: PlantElement[]) => elements.filter((e) => isOpenItem(e.status)).length + onlyInPdf(p, elements).length

function refreshSummary(p: MockPlant) {
  const elements = elementsOf(p)
  p.summary.openItemCount = openCount(p, elements)
  p.summary.elementCount = elements.length
  p.summary.locationNodeId = p.location?.nodeId ?? null
  p.summary.locationName = p.location?.name ?? null
  if (p.summary.status !== 'written') p.summary.status = p.summary.openItemCount === 0 && p.location ? 'ready' : 'draft'
  p.summary.updatedAt = now()
}

function model(p: MockPlant): PlantModel {
  const elements = elementsOf(p)
  return {
    ...p.summary,
    elements,
    relations: p.relations,
    issues: issuesOf(p, elements),
    location: p.location,
    useCaseId: p.useCaseId,
    pdfCheck: pdfCheckOf(p, elements),
    write: p.write,
    ignoredDataPoints: p.ignored,
    ignoredNote: p.ignoredNote,
  }
}

function violationsOf(elements: PlantElement[]): ShaclViolation[] {
  return elements
    .filter((e) => e.status !== 'excluded' && e.classes.some((c) => c.endsWith('Sensor')) && !e.observes)
    .map((e) => ({
      elementKey: e.key,
      focusNode: e.nodeId ?? e.key,
      shape: 's223:Sensor (sh:property s223:hasObservationLocation)',
      path: 's223:hasObservationLocation',
      message: 'Less than 1 values on s223:hasObservationLocation',
      severity: 'error' as const,
    }))
}

function validation(p: MockPlant): ValidationResult {
  const elements = elementsOf(p)
  const issues = issuesOf(p, elements)
  const violations = violationsOf(elements)
  return { ok: !issues.some((i) => i.severity === 'error') && !violations.length, issues, violations }
}

function plannedEvents(p: MockPlant): PlannedEvent[] {
  const events: PlannedEvent[] = []
  for (const e of elementsOf(p)) {
    if (e.status === 'excluded' || !e.nodeIds) continue
    e.nodeIds.forEach((id, i) => {
      if (p.written.has(id)) return
      const cls = e.classes[i] ?? e.classes[0]
      events.push({ type: 'node.upserted', elementKey: e.key, nodeId: id, classificationIdentifier: `http://data.ashrae.org/standard223#${cls}`, name: e.name })
      for (const doc of ['pdf', 'drawio'])
        events.push({ type: 'relation.upserted', elementKey: e.key, subject: nodeIdOf(p.summary.plantKey, doc), propertyUri: 'https://gaeco.ekkodale.com/ontology/mont#isAbout', object: id })
    })
  }
  return events
}

function bactwinMatch(p: MockPlant): BactwinMatch {
  const result: BactwinMatch = { matched: [], unmatched: [], ambiguous: [], candidates: BACTWIN }
  for (const e of elementsOf(p)) {
    if (e.status === 'excluded') continue
    for (const dp of e.dataPoints) {
      const propertyNodeId = nodeIdOf(p.summary.plantKey, e.key, `${dp}-prop`)
      const manual = p.bactwinLinks.get(dp)
      const token = new RegExp(`(^|[_\\s])${dp}($|[_\\s])`)
      const hits = manual ? BACTWIN.filter((c) => c.nodeId === manual) : BACTWIN.filter((c) => token.test(c.name ?? '') || token.test(c.description ?? ''))
      if (hits.length === 1)
        result.matched.push({ dataPointId: dp, elementKey: e.key, propertyNodeId, bactwinNodeId: hits[0].nodeId, bactwinName: hits[0].name, manual: !!manual, linked: p.bactwinLinks.has(dp) })
      else if (hits.length > 1) result.ambiguous.push({ dataPointId: dp, elementKey: e.key, propertyNodeId, candidates: hits })
      else result.unmatched.push({ dataPointId: dp, elementKey: e.key, propertyNodeId })
    }
  }
  return result
}

/** The mock interprets nothing: only the G318 schematic (same content) can be uploaded. */
async function readUpload({ pdf, drawio, plantKey }: UploadInput) {
  const xml = await drawio.text()
  const bytes = await pdf.arrayBuffer()
  const head = new TextDecoder().decode(new Uint8Array(bytes.slice(0, 5)))
  if (head !== '%PDF-') throw new ApiError(422, `${pdf.name} ist keine PDF-Datei.`)
  try {
    parseDrawio(xml)
  } catch (e) {
    throw new ApiError(422, e instanceof Error ? e.message : String(e))
  }
  if (!g318 || xml.replace(/\s+/g, '') !== g318.xml.replace(/\s+/g, ''))
    throw new ApiError(422, 'Im Mock-Modus kann nur das Schema der Anlage G318 (g318.drawio) eingelesen werden – das Mapping läuft im Service.')
  return { xml, bytes, key: plantKey?.trim() || 'G318', base: g318.base }
}

let mapping: Promise<SchemaMapping> | null = null

/** Mapping file plus the styles of the library symbols (as the service adds them). */
function loadMapping(): Promise<SchemaMapping> {
  mapping ??= (async () => {
    const [m, lib] = await Promise.all([
      fetchMock('schema-mapping.json').then((r) => r.json() as Promise<SchemaMapping>),
      fetchMock('gaeco-rlt.drawio').then((r) => r.text()),
    ])
    const libraryStyles: Record<string, string> = {}
    for (const c of parseDrawio(lib).pages[0].cells) {
      if (c.id.startsWith('lib_')) {
        libraryStyles[c.id] = Object.entries(c.style)
          .map(([k, v]) => (v === '' ? k : `${k}=${v}`))
          .join(';')
      }
    }
    return { ...m, libraryStyles }
  })()
  return mapping
}

export const mockBackend: Backend = {
  async listPlants() {
    await seed()
    await delay()
    return [...plants.values()].map((p) => ({ ...p.summary }))
  },
  async createPlant(input) {
    await seed()
    const { xml, bytes, key, base } = await readUpload(input)
    const p = addPlant(key, xml, bytes, structuredClone(base), input.pdf.name, input.drawio.name, `mock-${key}-${Date.now().toString(36)}`)
    return { ...p.summary }
  },
  async getPlant(id) {
    await seed()
    await delay()
    return model(plantOf(id))
  },
  async patchElement(id, key, patch) {
    await seed()
    const p = plantOf(id)
    if (!p.elements.some((e) => e.key === key)) throw new ApiError(404, `Element ${key} nicht gefunden.`)
    p.overrides.set(key, { ...(p.overrides.get(key) ?? {}), ...patch })
    refreshSummary(p)
    await delay()
    return model(p)
  },
  async replaceDrawio(id, drawio) {
    await seed()
    const p = plantOf(id)
    const xml = await drawio.text()
    if (!g318 || xml.replace(/\s+/g, '') !== g318.xml.replace(/\s+/g, ''))
      throw new ApiError(422, 'Im Mock-Modus kann nur das Schema der Anlage G318 eingelesen werden.')
    p.summary.drawioFileName = drawio.name
    refreshSummary(p)
    return model(p)
  },
  async setLocation(id, nodeId, useCaseId) {
    await seed()
    const p = plantOf(id)
    if (useCaseId !== USE_CASE.id) throw new ApiError(409, `Der Use Case ${useCaseId} ist Schema2Graph nicht zugewiesen.`)
    const loc = LOCATION_NAMES.get(nodeId)
    if (!loc) throw new ApiError(422, 'Der Ort muss ein IFC-Gebäude, -Geschoss oder -Raum sein.')
    p.location = { nodeId, ...loc }
    p.useCaseId = useCaseId
    refreshSummary(p)
    await delay()
    return model(p)
  },
  async ignoreDataPoints(id, ids, note) {
    await seed()
    const p = plantOf(id)
    const known = new Set(p.pdfCheck.dataPointIdsInPdf)
    const unknown = ids.filter((i) => !known.has(i))
    if (unknown.length) throw new ApiError(422, `Nicht im PDF: ${unknown.join(', ')}`)
    // like the service: the request replaces the list
    p.ignored = [...new Set(ids)]
    p.ignoredNote = note ?? null
    refreshSummary(p)
    await delay()
    return model(p)
  },
  async getMapping() {
    await delay()
    return loadMapping()
  },
  async getPdf(id) {
    await seed()
    return plantOf(id).pdf.slice(0)
  },
  async getDiagram(id) {
    await seed()
    return plantOf(id).xml
  },
  async validate(id) {
    await seed()
    await delay(400)
    return validation(plantOf(id))
  },
  async getPlan(id) {
    await seed()
    const p = plantOf(id)
    const events = plannedEvents(p)
    return { events, unchanged: p.written.size }
  },
  async write(id) {
    await seed()
    const p = plantOf(id)
    const v = validation(p)
    if (!v.ok) throw new ApiError(422, { title: 'Schreiben blockiert', issues: v.issues, violations: v.violations })
    const events = plannedEvents(p)
    await delay(600)
    events.forEach((e) => e.type === 'node.upserted' && e.nodeId && p.written.add(e.nodeId))
    if (!events.length) return { status: 'unchanged', sent: 0, unchanged: p.written.size }
    p.write = { status: 'confirmed', sentAt: now(), confirmedAt: now(), events: events.length, pending: 0, conflicts: 0, nodeCount: p.written.size, confirmedNodes: p.written.size }
    p.summary.status = 'written'
    p.summary.writtenAt = now()
    return { status: 'sent', sent: events.length, unchanged: 0 }
  },
  async getBactwin(id) {
    await seed()
    await delay()
    return bactwinMatch(plantOf(id))
  },
  async linkBactwin(id, pairs) {
    await seed()
    const p = plantOf(id)
    pairs.forEach((pair) => p.bactwinLinks.set(pair.dataPointId, pair.bactwinNodeId))
    let linked = 0
    for (const m of bactwinMatch(p).matched) {
      if (!p.bactwinLinks.has(m.dataPointId)) {
        p.bactwinLinks.set(m.dataPointId, m.bactwinNodeId)
        linked++
      }
    }
    return { linked: linked + pairs.length, unchanged: 0 }
  },
  async deletePlant(id) {
    await seed()
    plantOf(id)
    plants.delete(id)
  },
  async getUseCases() {
    await delay()
    return { listed: true, useCases: [USE_CASE] }
  },
  async getBuildings(useCaseId) {
    await delay()
    return useCaseId === USE_CASE.id ? BUILDINGS : []
  },
  async getBuildingTree(id, useCaseId) {
    await delay()
    if (useCaseId !== USE_CASE.id) throw new ApiError(409, `Der Use Case ${useCaseId} ist Schema2Graph nicht zugewiesen.`)
    if (id !== BUILDING_ID) throw new ApiError(404, 'Gebäude nicht gefunden.')
    return TREE
  },
  async getViewerNode(nodeId) {
    await seed()
    for (const p of plants.values()) {
      const k = p.summary.plantKey
      const base = { plantId: p.summary.id, plantKey: k, plantName: p.summary.name, documentNodeId: nodeIdOf(k, 'pdf'), diagramNodeId: nodeIdOf(k, 'drawio') }
      if (nodeId === base.documentNodeId || nodeId === base.diagramNodeId) return { nodeId, ...base, elementKey: null, cellId: null, neighbours: [] }
      const el = elementsOf(p).find((e) => e.nodeId === nodeId || e.nodeIds?.includes(nodeId))
      if (el) {
        const neighbours = p.relations.filter((r) => r.from === el.key || r.to === el.key).map((r) => (r.from === el.key ? r.to : r.from))
        return { nodeId, ...base, elementKey: el.key, cellId: el.cellId, pdf: el.pdf, neighbours }
      }
    }
    throw new ApiError(404, 'Knoten gehört zu keiner Schema2Graph-Anlage.')
  },
  async getViewerElements(plantId) {
    await seed()
    return elementsOf(plantOf(plantId)).map(
      (e): ViewerElement => ({
        key: e.key,
        cellId: e.cellId,
        labelCellId: e.labelCellId ?? null,
        nodeId: e.nodeId ?? null,
        nodeIds: e.nodeIds,
        classification: e.classification ?? null,
        name: e.name,
        classes: e.classes,
        status: e.status,
        pdf: e.pdf,
        pdfDataPoints: e.pdfDataPoints,
      }),
    )
  },
}

/** Node id the mock gives an element – for the standalone viewer demo. */
export const mockNodeId = nodeIdOf
