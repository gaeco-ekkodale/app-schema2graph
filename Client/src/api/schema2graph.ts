// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { api } from './client'
import { mockBackend } from '../mocks/mockApi'
import type {
  AssignedUseCases,
  BactwinLinkResult,
  BactwinMatch,
  BactwinPair,
  Building,
  BuildingTree,
  ElementPatch,
  PlantModel,
  SchemaMapping,
  PlantSummary,
  ValidationResult,
  ViewerElement,
  ViewerNodeContext,
  WritePlan,
  WriteResult,
} from '../types'

// Calls of the Schema2Graph service (docs/developer/02-interfaces.md). With
// VITE_USE_MOCK=true every call is answered in the browser from the G318 test data.

export interface UploadInput {
  pdf: File
  drawio: File
  plantKey?: string
}

export interface Backend {
  listPlants(): Promise<PlantSummary[]>
  createPlant(input: UploadInput): Promise<PlantSummary>
  getPlant(id: string): Promise<PlantModel>
  patchElement(id: string, key: string, patch: ElementPatch): Promise<PlantModel>
  replaceDrawio(id: string, drawio: File): Promise<PlantModel>
  /** The location in the graph of the use case, which becomes the plant's target. */
  setLocation(id: string, nodeId: string, useCaseId: string): Promise<PlantModel>
  /** Data point ids of the PDF that do not belong to the plant (open items "only in the PDF"). */
  ignoreDataPoints(id: string, ids: string[], note?: string): Promise<PlantModel>
  getMapping(): Promise<SchemaMapping>
  getPdf(id: string): Promise<ArrayBuffer>
  getDiagram(id: string, corrected: boolean): Promise<string>
  validate(id: string): Promise<ValidationResult>
  getPlan(id: string): Promise<WritePlan>
  write(id: string): Promise<WriteResult>
  getBactwin(id: string): Promise<BactwinMatch>
  linkBactwin(id: string, pairs: BactwinPair[]): Promise<BactwinLinkResult>
  deletePlant(id: string, graph: boolean): Promise<void>
  getUseCases(): Promise<AssignedUseCases>
  getBuildings(useCaseId: string): Promise<Building[]>
  getBuildingTree(id: string, useCaseId: string): Promise<BuildingTree>
  getViewerNode(nodeId: string): Promise<ViewerNodeContext>
  getViewerElements(plantId: string): Promise<ViewerElement[]>
}

const enc = encodeURIComponent

const httpBackend: Backend = {
  listPlants: () => api.get('/api/plants'),
  createPlant: ({ pdf, drawio, plantKey }) => {
    const form = new FormData()
    form.append('pdf', pdf)
    form.append('drawio', drawio)
    if (plantKey) form.append('plantKey', plantKey)
    return api.postForm('/api/plants', form)
  },
  getPlant: (id) => api.get(`/api/plants/${enc(id)}`),
  patchElement: (id, key, patch) => api.patch(`/api/plants/${enc(id)}/elements/${enc(key)}`, patch),
  replaceDrawio: (id, drawio) => {
    const form = new FormData()
    form.append('drawio', drawio)
    return api.putForm(`/api/plants/${enc(id)}/drawio`, form)
  },
  setLocation: (id, nodeId, useCaseId) => api.put(`/api/plants/${enc(id)}/location`, { nodeId, useCaseId }),
  ignoreDataPoints: (id, ids, note) => api.put(`/api/plants/${enc(id)}/ignored-data-points`, { ids, note: note ?? null }),
  getMapping: () => api.get('/api/mapping'),
  getPdf: (id) => api.bytes(`/api/plants/${enc(id)}/pdf`),
  getDiagram: (id, corrected) => api.text(`/api/plants/${enc(id)}/diagram?corrected=${corrected}`),
  validate: (id) => api.post(`/api/plants/${enc(id)}/validate`, {}),
  getPlan: (id) => api.get(`/api/plants/${enc(id)}/plan`),
  write: (id) => api.post(`/api/plants/${enc(id)}/write`, {}),
  getBactwin: (id) => api.get(`/api/plants/${enc(id)}/bactwin`),
  linkBactwin: (id, pairs) => api.post(`/api/plants/${enc(id)}/bactwin`, { pairs }),
  deletePlant: (id, graph) => api.delete(`/api/plants/${enc(id)}${graph ? '?graph=true' : ''}`),
  getUseCases: () => api.get('/api/use-cases'),
  getBuildings: (useCaseId) => api.get(`/api/buildings?useCaseId=${enc(useCaseId)}`),
  getBuildingTree: (id, useCaseId) => api.get(`/api/buildings/${enc(id)}/tree?useCaseId=${enc(useCaseId)}`),
  getViewerNode: (nodeId) => api.get(`/api/viewer/nodes/${enc(nodeId)}`),
  getViewerElements: (plantId) => api.get(`/api/viewer/plants/${enc(plantId)}/elements`),
}

export const USE_MOCK = import.meta.env.VITE_USE_MOCK === 'true'

export const backend: Backend = USE_MOCK ? mockBackend : httpBackend
