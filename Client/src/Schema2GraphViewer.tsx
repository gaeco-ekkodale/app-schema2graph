// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { backend } from './api/schema2graph'
import { ApiError } from './api/client'
import { PluginShell } from './shared/PluginShell'
import { ErrorBox, Spinner } from './shared/ui'
import { SchematicViewer } from './viewer/SchematicViewer'
import { usePlantFiles } from './viewer/usePlantFiles'
import ConsumptionProgressSnackbar from './features/ConsumptionProgress/ConsumptionProgressSnackbar'
import { selectionOf, type Selection, type ViewerProps } from './shared/pluginProps'
import { markOfStatus, STATUS_BADGE, STATUS_LABELS, type Mark } from './viewer/marks'
import { typeLabel } from './shared/labels'
import type { ViewerElement, ViewerNodeContext } from './types'
import './index.css'

/**
 * The viewer "Schema" in the PluginHost's viewer bar (its own container, app.mfe.viewer.* labels):
 * the schematic the selected node comes from, read-only. Tabs "Original (PDF)" and "Schema (drawio)",
 * zoomed to the element of the selection. Clicking another element selects its node in the host
 * (`select`); without one only the viewer's selection moves. keepMounted: a new selection only moves
 * the focus.
 */
export default function Schema2GraphViewer({ selection, select }: ViewerProps) {
  const nodeId = selection?.nodeId ?? null
  return (
    <PluginShell>
      <ConsumptionProgressSnackbar silent />
      <div className="flex min-h-[28rem] min-h-0 flex-1 flex-col">
        {nodeId ? (
          <NodeSchematic nodeId={nodeId} select={select} />
        ) : (
          <p className="p-4 text-sm text-gray-500">Einen Knoten einer Anlage wählen – der Viewer zeigt ihn im Schema und im Original-PDF.</p>
        )}
      </div>
    </PluginShell>
  )
}

type Select = (selection: Selection | null, options?: { showViewers?: boolean }) => void

function NodeSchematic({ nodeId, select }: { nodeId: string; select?: Select }) {
  // Keep the previous node while the next loads: the plant view stays mounted (keepMounted).
  const ctx = useQuery({ queryKey: ['viewer-node', nodeId], queryFn: () => backend.getViewerNode(nodeId), retry: false, placeholderData: (prev) => prev })

  if (ctx.isLoading) return <Spinner label="Schema der Anlage wird gesucht…" />
  if (ctx.error) {
    if (ctx.error instanceof ApiError && ctx.error.status === 404)
      return (
        <p className="p-4 text-sm text-gray-500">
          Dieser Knoten gehört zu keiner Anlage aus Schema2Graph. Der Viewer „Schema“ zeigt Komponenten, Sensoren und Aktoren von Anlagen, die aus einem
          Anlagenschema geschrieben wurden.
        </p>
      )
    return <ErrorBox error={ctx.error} prefix="Schema konnte nicht geladen werden" />
  }
  if (!ctx.data) return null
  return <PlantSchematic key={ctx.data.plantId} ctx={ctx.data} selectNode={select} />
}

function PlantSchematic({ ctx, selectNode }: { ctx: ViewerNodeContext; selectNode?: Select }) {
  const elements = useQuery({ queryKey: ['viewer-elements', ctx.plantId], queryFn: () => backend.getViewerElements(ctx.plantId), staleTime: 60_000 })
  const files = usePlantFiles(ctx.plantId)
  const [selectedKey, setSelectedKey] = useState<string | null>(ctx.elementKey)
  const [token, setToken] = useState(0)

  // keepMounted: the host passes a new nodeId → follow it (during render, not in an effect)
  const followKey = `${ctx.nodeId}|${ctx.elementKey}`
  const [followed, setFollowed] = useState(followKey)
  if (followed !== followKey) {
    setFollowed(followKey)
    setSelectedKey(ctx.elementKey)
    setToken((t) => t + 1)
  }

  const marks = useMemo(() => {
    const m: Record<string, Mark> = {}
    elements.data?.forEach((e) => {
      const mark = markOfStatus(e.status)
      if (mark) m[e.key] = mark
    })
    return m
  }, [elements.data])

  const select = (key: string | null) => {
    setSelectedKey(key)
    const el = key ? elements.data?.find((e) => e.key === key) : undefined
    const selection = selectionOf(el)
    if (selection && selection.nodeId !== ctx.nodeId) selectNode?.(selection)
  }

  if (elements.error) return <ErrorBox error={elements.error} prefix="Elemente der Anlage konnten nicht geladen werden" />
  const selected = elements.data?.find((e) => e.key === selectedKey)

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <ElementInfo ctx={ctx} element={selected} onSelect={select} elements={elements.data ?? []} />
      <SchematicViewer
        pdf={files.pdf}
        drawio={files.drawio}
        elements={elements.data ?? []}
        selectedKey={selectedKey}
        onSelect={select}
        marks={marks}
        focusToken={token}
        defaultTab="drawio"
        title={`${ctx.plantName || ctx.plantKey} · Element im Schema anklicken`}
      />
    </div>
  )
}

function ElementInfo({ ctx, element, elements, onSelect }: { ctx: ViewerNodeContext; element?: ViewerElement; elements: ViewerElement[]; onSelect: (key: string) => void }) {
  if (!element) {
    return (
      <div className="border-b border-gray-200 bg-white px-3 py-2 text-xs text-gray-600">
        <span className="font-medium text-gray-900">{ctx.plantName || ctx.plantKey}</span> – {ctx.elementKey ? 'dieses Element ist im Schema nicht eingezeichnet.' : 'ein Element im Schema anklicken, um es zu wählen.'}
      </div>
    )
  }
  const neighbours = element.key === ctx.elementKey ? ctx.neighbours : []
  const dataPoints = element.dataPoints?.length ? element.dataPoints : element.pdfDataPoints.map((d) => d.id)
  return (
    <div className="space-y-1 border-b border-gray-200 bg-white px-3 py-2 text-xs">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <span className="font-semibold text-gray-900">{element.name}</span>
        <span className="text-gray-500" title={`223P: ${element.classes.join(', ')}`}>
          {typeLabel(element)}
        </span>
        <span className="text-gray-400">· {ctx.plantName || ctx.plantKey}</span>
        <span className={`ml-auto rounded px-1.5 py-0.5 text-[10px] font-medium ${STATUS_BADGE[element.status]}`}>{STATUS_LABELS[element.status]}</span>
      </div>
      {dataPoints.length > 0 && <div className="text-gray-600">Datenpunkte: {dataPoints.join(', ')}</div>}
      {neighbours.length > 0 && (
        <div className="flex flex-wrap items-center gap-1 text-gray-600">
          Verbunden mit:
          {neighbours.map((k) => (
            <button key={k} type="button" onClick={() => onSelect(k)} className="rounded bg-gray-100 px-1.5 hover:bg-primary/10">
              {elements.find((e) => e.key === k)?.name ?? k}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
