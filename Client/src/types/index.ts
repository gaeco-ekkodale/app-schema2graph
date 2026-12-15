// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// Shapes of the Schema2Graph service API (docs/developer/02-interfaces.md). The service
// writes camelCase JSON. Field names the architecture leaves open are documented in
// docs/developer/02-interfaces.md; the mock API (src/mocks/mockApi.ts) implements exactly these shapes.

/** Review status of an element (from the mapping, or set in the review). */
export type ElementStatus = 'ok' | 'assumption' | 'check' | 'unclassified' | 'excluded'

/** Source position in the PDF: page (1-based), x/y/w/h in PDF points, origin top left. */
export interface PdfBox {
  page: number
  x: number
  y: number
  w: number
  h: number
}

export interface DataPointBox {
  id: string
  box: PdfBox
}

export type PlantStatus = 'draft' | 'ready' | 'written' | 'failed'

export interface PlantSummary {
  id: string
  plantKey: string
  name: string
  status: PlantStatus
  createdAt: string
  updatedAt?: string | null
  pdfFileName: string
  drawioFileName: string
  elementCount: number
  openItemCount: number
  locationNodeId?: string | null
  locationName?: string | null
  writtenAt?: string | null
}

export type Severity = 'error' | 'warning' | 'info'

export interface Issue {
  severity: Severity
  code: string
  message: string
  elementKey?: string | null
  field?: string | null
}

export interface ShaclViolation {
  elementKey?: string | null
  /** Name of the focus node, when the service knows it. */
  nodeName?: string | null
  focusNode: string
  shape: string
  path?: string | null
  message: string
  severity: Severity
}

export interface PlantElement {
  /** Element key = cell id of the symbol in the drawio. */
  key: string
  cellId: string
  /** Text cell of the drawio that labels the element. */
  labelCellId?: string | null
  /** Mapping rule that produced the element (`symbols[].id` of ontology/schema-mapping.json, `override`, …). */
  rule?: string | null
  /** Kind from the mapping: equipment, sensor, actuator, junction, terminal, virtual, unclassified. */
  kind?: string | null
  classes: string[]
  name: string
  dataPoints: string[]
  signals: string[]
  status: ElementStatus
  note?: string | null
  container?: string | null
  quantity?: string[]
  pdf?: PdfBox | null
  pdfDataPoints: DataPointBox[]
  /** Primary graph node id of the element (UUIDv5 over plant key and element key). */
  nodeId?: string | null
  /** Every node the element becomes (split sensors, properties, external references …). */
  nodeIds?: string[]
  /** Class IRI of the primary node (223P class of the element): the classification of the host selection. */
  classification?: string | null
  /** Fields changed in the review (overrides on top of the interpretation). */
  overridden?: string[]
  /** Element key of the observed / actuated element (from the interpretation or an override). */
  observes?: string | null
  actuates?: string | null
}

export type Relation = 'cnx' | 'observes' | 'actuates' | 'contains' | 'computedFrom'

export interface PlantRelation {
  cellId: string
  rel: Relation
  medium?: string | null
  from: string
  to: string
}

export interface PdfCheck {
  vectorText: boolean
  pageCount: number
  dataPointIdsInPdf: string[]
  /** Data point ids of the drawio that do not occur in the PDF text. */
  missingInPdf: string[]
  /** Data point ids of the PDF without element (open items until assigned or ignored). */
  missingInModel: string[]
  /** Title block of the plan, as far as the service could read it. */
  title?: string | null
  planDate?: string | null
  author?: string | null
}

export interface PlantLocation {
  nodeId: string
  name: string | null
  classificationIdentifier: string
  kind?: string | null
}

export interface WriteState {
  status: 'none' | 'pending' | 'confirmed' | 'failed'
  sentAt?: string | null
  confirmedAt?: string | null
  /** Events of the last snapshot batch. */
  events: number
  /** Written nodes the use case does not show (yet). */
  pending: number
  /** Open conflicts the applied batch created (resolved in the event router UI). */
  conflicts: number
  nodeCount: number
  confirmedNodes: number
  /** The batch of the last write; a rejected batch stays pending, its reasons are in the event router UI. */
  batchId?: string | null
}

export interface PlantModel extends PlantSummary {
  elements: PlantElement[]
  relations: PlantRelation[]
  issues: Issue[]
  location?: PlantLocation | null
  pdfCheck?: PdfCheck | null
  write?: WriteState | null
  /** Ids of the PDF the user ignored (not part of the plant), with one note for the list. */
  ignoredDataPoints?: string[]
  ignoredNote?: string | null
  /** The use case the plant is written to, chosen with the location; fixed once written. */
  useCaseId?: string | null
}

// --- Use cases (GET /api/use-cases): the ones assigned to the app in PlatformConfig ---------------

export interface UseCase {
  id: string
  name: string
}

export interface AssignedUseCases {
  /** False while the service does not know yet which use cases are assigned. */
  listed: boolean
  useCases: UseCase[]
}

// --- Mapping schematic -> 223P (GET /api/mapping = ontology/schema-mapping.json) -----------------

export interface MappingSymbol {
  id: string
  match: { stencil?: string; shape?: string; text?: string; fill?: string; maxSize?: number; minSize?: number }
  kind: string
  classes: string[]
  quantities?: string[]
  name?: string
  status?: string
}

export interface SchemaMapping {
  version: string
  ontology?: string
  library?: string
  symbols: MappingSymbol[]
  terminals?: Record<string, string>
  flowLines?: { minStrokeWidth?: number; medium?: string; colors?: Record<string, string> }
  functionLines?: { rules: { from: string; to: string; rel: string }[] }
  labels?: { pattern?: string; roles?: Record<string, string>; virtual?: string[] }
  /** Style (with `shape=stencil(…)`) of each library symbol, by library cell id – the service adds it. */
  libraryStyles?: Record<string, string>
}

/** PATCH /plants/{id}/elements/{key} – only the fields that change. */
export interface ElementPatch {
  classes?: string[]
  name?: string
  dataPoints?: string[]
  signals?: string[]
  status?: ElementStatus
  container?: string | null
  observes?: string | null
  actuates?: string | null
  /** Corrected source box in the PDF. */
  pdf?: PdfBox | null
}

export interface ValidationResult {
  ok: boolean
  issues: Issue[]
  violations: ShaclViolation[]
}

export type EventType = 'node.upserted' | 'node.deleted' | 'relation.upserted' | 'relation.deleted'

export interface PlannedEvent {
  type: EventType
  elementKey?: string | null
  nodeId?: string | null
  classificationIdentifier?: string | null
  name?: string | null
  subject?: string | null
  propertyUri?: string | null
  object?: string | null
}

export interface WritePlan {
  events: PlannedEvent[]
  unchanged: number
  /** Counts of the service (the mock leaves them out). */
  nodeCount?: number
  relationCount?: number
  nodesCreated?: number
  nodesChanged?: number
  nodesDeleted?: number
  relationsCreated?: number
  relationsDeleted?: number
}

export interface WriteResult {
  status: 'sent' | 'unchanged' | 'blocked'
  sent: number
  unchanged: number
  nodesCreated?: number
  nodesChanged?: number
  nodesDeleted?: number
  issues?: Issue[]
  violations?: ShaclViolation[]
}

// --- BACtwin link (PBI 9910) ------------------------------------------------------------------

export interface BactwinCandidate {
  nodeId: string
  name: string | null
  bas?: string | null
  description?: string | null
}

export interface BactwinMatched {
  dataPointId: string
  elementKey: string
  propertyNodeId: string
  bactwinNodeId: string
  bactwinName: string | null
  manual?: boolean
  linked: boolean
}

export interface BactwinUnmatched {
  dataPointId: string
  elementKey: string
  propertyNodeId: string
}

export interface BactwinAmbiguous extends BactwinUnmatched {
  candidates: BactwinCandidate[]
}

export interface BactwinMatch {
  matched: BactwinMatched[]
  unmatched: BactwinUnmatched[]
  ambiguous: BactwinAmbiguous[]
  /** Every BACtwin data point of the building, for manual pairing. */
  candidates: BactwinCandidate[]
}

export interface BactwinPair {
  dataPointId: string
  bactwinNodeId: string
}

export interface BactwinLinkResult {
  linked: number
  unchanged: number
}

// --- Location (projection, like BACtwin) -------------------------------------------------------

export interface Building {
  id: string
  name: string | null
  buildingCode: string | null
  classificationIdentifier: string
  classification: string
  hasModel: boolean
  ifcBuildings: { id: string; name: string | null; ifcGlobalId: string | null }[]
}

export interface TreeSpace {
  id: string
  name: string | null
  ifcGlobalId: string | null
}

export interface TreeStorey {
  id: string
  name: string | null
  ifcGlobalId: string | null
  spaces: TreeSpace[]
}

export interface BuildingTree {
  id: string
  name: string | null
  classificationIdentifier: string
  ifcBuildings: { id: string; name: string | null; ifcGlobalId: string | null }[]
  storeys: TreeStorey[]
}

// --- Node viewer --------------------------------------------------------------------------------

/** GET /viewer/nodes/{nodeId}: where a graph node sits in its plant's schematic. */
export interface ViewerNodeContext {
  nodeId: string
  plantId: string
  plantKey: string
  plantName: string
  /** Null for the plant documents themselves (mont:SchematicDocument / mont:SchematicDiagram). */
  elementKey: string | null
  cellId: string | null
  pdf?: PdfBox | null
  documentNodeId?: string | null
  diagramNodeId?: string | null
  neighbours: string[]
}

/** GET /viewer/plants/{id}/elements */
export interface ViewerElement {
  key: string
  cellId: string
  nodeId: string | null
  nodeIds?: string[]
  /** Class IRI of the primary node: the classification of the host selection. */
  classification?: string | null
  name: string
  classes: string[]
  status: ElementStatus
  pdf?: PdfBox | null
  pdfDataPoints: DataPointBox[]
  labelCellId?: string | null
  /** Data point ids of the element (the service sends them; the mock leaves them out). */
  dataPoints?: string[]
}
