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
import { parseDrawio, selectPage } from '../drawio/parse'
import type { DataPointBox, ElementStatus, PdfBox } from '../types'
import { ErrorBox, Spinner } from '../shared/ui'
import { DrawioView } from './DrawioView'
import { PdfView } from './PdfView'
import type { Mark } from './marks'

/** What both views need of an element: key, name, source positions, cell. */
export interface SchematicElement {
  key: string
  cellId?: string | null
  labelCellId?: string | null
  name: string
  status?: ElementStatus
  pdf?: PdfBox | null
  pdfDataPoints: DataPointBox[]
}

export type SchematicTab = 'pdf' | 'drawio'

/**
 * The schematic of a plant, read-only: the original PDF and the drawio (the normal schematic,
 * drawn with the gaeco RLT symbols), switchable. Both are loaded, never generated. The selection is a element key and is
 * shared with whatever sits next to the viewer (table, graph): selecting an element zooms to it in
 * the active view; clicking an element in a view reports its key.
 */
export function SchematicViewer({
  pdf,
  drawio,
  elements,
  selectedKey,
  onSelect,
  marks,
  focusToken,
  defaultTab = 'drawio',
  tab: controlledTab,
  onTabChange,
  title,
}: {
  pdf: { data?: ArrayBuffer; isLoading?: boolean; error?: unknown }
  drawio: { xml?: string; isLoading?: boolean; error?: unknown }
  elements: SchematicElement[]
  selectedKey?: string | null
  onSelect?: (key: string | null) => void
  marks?: Record<string, Mark>
  /** Changes to re-zoom to the same selection (e.g. "show" clicked twice). */
  focusToken?: string | number | null
  defaultTab?: SchematicTab
  /** Controlled tab (e.g. kept in the URL); without it the viewer keeps its own. */
  tab?: SchematicTab
  onTabChange?: (tab: SchematicTab) => void
  title?: string
}) {
  const [ownTab, setOwnTab] = useState<SchematicTab>(defaultTab)
  const tab = controlledTab ?? ownTab
  const setTab = (t: SchematicTab) => {
    setOwnTab(t)
    onTabChange?.(t)
  }

  const parsed = useMemo(() => {
    if (!drawio.xml) return null
    try {
      return { page: selectPage(parseDrawio(drawio.xml)) }
    } catch (e) {
      return { error: e }
    }
  }, [drawio.xml])

  const selected = elements.find((e) => e.key === selectedKey)
  const noPdfPosition = selected && !selected.pdf && !selected.pdfDataPoints.length

  return (
    <div className="flex min-h-0 flex-1 flex-col border-t border-gray-200 bg-white md:border-t-0">
      <div className="flex flex-wrap items-center gap-1 border-b border-gray-200 px-2 py-1.5 text-sm">
        <div role="tablist" aria-label="Ansicht" className="flex gap-1">
          {(
            [
              ['pdf', 'Original-PDF', 'Das Original-Schema als PDF'],
              ['drawio', 'Schema', 'Das nachgezeichnete Schema (drawio)'],
            ] as [SchematicTab, string, string][]
          ).map(([key, label, hint]) => (
            <button
              key={key}
              type="button"
              role="tab"
              aria-selected={tab === key}
              title={hint}
              onClick={() => setTab(key)}
              className={`rounded-md px-2.5 py-1 font-medium ${tab === key ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`}
            >
              {label}
            </button>
          ))}
        </div>
        <span className="ml-2 min-w-0 flex-1 truncate text-xs text-gray-500">
          {selected ? (
            <>
              <span className="font-medium text-gray-800">{selected.name}</span>
              {tab === 'pdf' && noPdfPosition && <span className="ml-2 text-amber-700">im PDF nicht verortet</span>}
            </>
          ) : (
            title
          )}
        </span>
        <span className="text-[11px] text-gray-400" title="Die Ansicht ändert nichts; Korrekturen über die Elementliste">
          nur Ansicht
        </span>
      </div>

      {tab === 'pdf' ? (
        pdf.error ? (
          <ErrorBox error={pdf.error} prefix="PDF konnte nicht geladen werden" />
        ) : pdf.data ? (
          <PdfView data={pdf.data} elements={elements} selectedKey={selectedKey} onSelect={onSelect} marks={marks} focusToken={`${focusToken ?? ''}/pdf`} />
        ) : (
          <Spinner label="PDF wird geladen…" />
        )
      ) : drawio.error ? (
        <ErrorBox error={drawio.error} prefix="Schema konnte nicht geladen werden" />
      ) : parsed?.error ? (
        <ErrorBox error={parsed.error} prefix="Schema konnte nicht gelesen werden" />
      ) : parsed?.page ? (
        <DrawioView page={parsed.page} elements={elements} selectedKey={selectedKey} onSelect={onSelect} marks={marks} focusToken={`${focusToken ?? ''}/drawio`} />
      ) : (
        <Spinner label="Schema wird geladen…" />
      )}
    </div>
  )
}
