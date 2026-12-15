// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useMemo, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import { btn } from '../shared/buttons'
import { openPdfIds, plantFacts, plural, typeLabel } from '../shared/labels'
import { Disclosure, ErrorBox, Fact, Fields } from '../shared/ui'
import type { PlantModel } from '../types'
import { SchematicViewer, type SchematicTab } from '../viewer/SchematicViewer'
import { usePlantFiles } from '../viewer/usePlantFiles'
import { ElementTable } from './ElementTable'
import { ElementEditor } from './ElementEditor'
import { marksOf } from './review'

/** The PDF check as label/value rows: kind of PDF, title block, ids missing on either side, ignored ids. */
function pdfRows(plant: PlantModel): [string, ReactNode][] {
  const c = plant.pdfCheck!
  const rows: [string, ReactNode][] = [
    ['PDF', c.vectorText ? 'Vektor-PDF, Text lesbar' : <span className="font-semibold text-red-700">Scan ohne Vektortext – wird nicht unterstützt</span>],
  ]
  const head = [c.title, c.planDate, c.author].filter(Boolean).join(' · ')
  if (head) rows.push(['Plankopf', head])
  rows.push(['Datenpunkt-IDs im PDF', c.dataPointIdsInPdf.length])
  if (c.missingInPdf.length) rows.push(['Nicht im PDF gefunden', <span className="text-red-700">{c.missingInPdf.join(', ')}</span>])
  const open = openPdfIds(plant)
  if (open.length) rows.push(['Nur im PDF', <span className="text-red-700">{open.join(', ')}</span>])
  if (plant.ignoredDataPoints?.length) rows.push(['Gehören nicht zur Anlage', `${plant.ignoredDataPoints.join(', ')}${plant.ignoredNote ? ` – ${plant.ignoredNote}` : ''}`])
  rows.push(['Quellen', `${plant.pdfFileName} · ${plant.drawioFileName}`])
  return rows
}

/** What the app recognised and what is still open, as cards; the PDF check itself behind "Details". */
function ModelSummary({ plant, onNext }: { plant: PlantModel; onNext: () => void }) {
  const f = plantFacts(plant)
  const c = plant.pdfCheck
  // Same count as the step bar and the plant list: every error of the checks except the missing location.
  const open = plant.openItemCount
  return (
    <div className="space-y-2 border-b border-gray-200 bg-white px-3 py-2.5">
      <div className="flex flex-wrap items-start gap-x-4 gap-y-2">
        <p className="min-w-0 flex-1 basis-80 text-sm text-gray-600">
          Das <strong className="font-semibold text-gray-800">Zwischenmodell</strong> zeigt, was die App im Schema erkannt hat. Ein Klick auf ein Element zeigt es
          im Schema und im Original-PDF. Offene Punkte werden nicht geschrieben, bis sie geklärt sind.
        </p>
        {open === 0 && (
          <button type="button" onClick={onNext} className={btn.primary}>
            {plant.location ? 'Weiter: Prüfen & Schreiben →' : 'Weiter: Ort wählen →'}
          </button>
        )}
      </div>
      <div className="flex flex-wrap gap-2" aria-label="Kennzahlen des Zwischenmodells">
        <Fact value={f.equipment} label="Komponenten" title="Klappen, Filter, Register, Ventilatoren, Befeuchter, Pumpen, Umrichter, Schalter" />
        <Fact value={f.sensors} label="Sensoren" />
        <Fact value={f.actuators} label="Aktoren" />
        <Fact
          value={c ? `${f.assignedDataPoints} / ${f.dataPointsInPdf - f.ignoredDataPoints}` : '–'}
          label="Datenpunkte zugeordnet"
          title={f.ignoredDataPoints ? `${plural(f.ignoredDataPoints, 'Datenpunkt gehört', 'Datenpunkte gehören')} nicht zur Anlage` : undefined}
        />
        <Fact value={open} label={open === 1 ? 'offener Punkt' : 'offene Punkte'} tone={open ? 'error' : 'ok'} />
        <Fact value={f.assumptions} label={f.assumptions === 1 ? 'Annahme' : 'Annahmen'} tone={f.assumptions ? 'warn' : 'neutral'} title="Zuordnung ohne eindeutige Entsprechung in 223P – dokumentiert, blockiert nicht" />
      </div>
      <Disclosure summary="Details zur PDF-Prüfung">
        {c ? (
          <Fields rows={pdfRows(plant)} />
        ) : (
          <p className="text-gray-500">Die PDF-Prüfung ist für diese Anlage nicht verfügbar.</p>
        )}
      </Disclosure>
    </div>
  )
}

/**
 * Data point ids that stand on the terminal strip of the PDF but at no element of the schematic
 * (G318: SV3, SV17). Each blocks writing until it is assigned to an element or ignored.
 */
function OnlyInPdf({ plant, onSelect }: { plant: PlantModel; onSelect: (key: string) => void }) {
  const qc = useQueryClient()
  const ids = openPdfIds(plant)
  const [target, setTarget] = useState<Record<string, string>>({})
  const [note, setNote] = useState<Record<string, string>>({})
  const [done, setDone] = useState<string | null>(null)
  const settle = (model: PlantModel, message: string) => {
    qc.setQueryData(['plant', plant.id], model)
    void qc.invalidateQueries({ queryKey: ['plants'] })
    setDone(message)
  }
  const assign = useMutation({
    mutationFn: ({ id, key }: { id: string; key: string }) => {
      const el = plant.elements.find((e) => e.key === key)!
      return backend.patchElement(plant.id, key, { dataPoints: [...el.dataPoints, id] })
    },
    onSuccess: (model, v) => {
      const name = model.elements.find((e) => e.key === v.key)?.name ?? v.key
      settle(model, `${v.id} gehört jetzt zu „${name}“.`)
      onSelect(v.key)
    },
  })
  const ignore = useMutation({
    // The service keeps one list (PUT replaces it): send the ids ignored so far plus this one.
    mutationFn: ({ id, text }: { id: string; text: string }) =>
      backend.ignoreDataPoints(plant.id, [...(plant.ignoredDataPoints ?? []).filter((i) => i !== id), id], text || plant.ignoredNote || undefined),
    onSuccess: (model, v) => settle(model, `${v.id} ist als „gehört nicht zur Anlage“ vermerkt.`),
  })
  if (!ids.length) return done ? <div className="border-b border-green-200 bg-green-50 px-3 py-1.5 text-xs text-green-800" role="status">{done} Alle Datenpunkte des PDF sind geklärt.</div> : null
  const candidates = plant.elements.filter((e) => e.status !== 'excluded' && !e.classes.includes('Plant'))
  return (
    <div className="border-b border-red-200 bg-red-50 px-3 py-2 text-xs text-red-900" aria-label="Datenpunkte nur im PDF">
      <div className="font-semibold">Offen: {plural(ids.length, 'Datenpunkt steht', 'Datenpunkte stehen')} nur im PDF</div>
      <p className="mb-1.5 text-red-800">
        Auf der Klemmleiste des PDF, aber an keinem Element im Schema. Einem Element zuordnen – oder vermerken, dass der Datenpunkt nicht zur Anlage gehört.
      </p>
      {done && (
        <p className="mb-1 text-green-800" role="status">
          {done}
        </p>
      )}
      {ids.map((id) => (
        <div key={id} className="flex flex-wrap items-center gap-1.5 py-0.5">
          <code className="w-12 font-semibold">{id}</code>
          <select
            aria-label={`Element für ${id}`}
            value={target[id] ?? ''}
            onChange={(e) => setTarget({ ...target, [id]: e.target.value })}
            className="min-w-40 max-w-72 rounded border border-red-200 bg-white px-1 py-0.5"
          >
            <option value="">Element wählen…</option>
            {candidates.map((e) => (
              <option key={e.key} value={e.key}>
                {e.name} ({typeLabel(e)})
              </option>
            ))}
          </select>
          <button
            type="button"
            disabled={!target[id] || assign.isPending}
            onClick={() => assign.mutate({ id, key: target[id] })}
            className="rounded border border-primary bg-white px-2 py-0.5 font-medium text-primary disabled:opacity-40"
          >
            Zuordnen
          </button>
          <span className="px-1 text-red-700">oder</span>
          <input
            aria-label={`Begründung für ${id}`}
            value={note[id] ?? ''}
            onChange={(e) => setNote({ ...note, [id]: e.target.value })}
            placeholder="Begründung, z. B. andere Anlage"
            className="min-w-32 flex-1 rounded border border-red-200 bg-white px-1.5 py-0.5"
          />
          <button
            type="button"
            disabled={ignore.isPending}
            onClick={() => ignore.mutate({ id, text: note[id] ?? '' })}
            className="rounded border border-gray-400 bg-white px-2 py-0.5 text-gray-700 disabled:opacity-40"
          >
            Gehört nicht zur Anlage
          </button>
        </div>
      ))}
      {assign.error && <ErrorBox error={assign.error} prefix="Nicht zugeordnet" />}
      {ignore.error && <ErrorBox error={ignore.error} prefix="Nicht vermerkt" />}
    </div>
  )
}

/**
 * Step "Modell prüfen": the elements of the drawio next to the schematic (PDF / drawio). Selecting a row
 * zooms the viewer to the element, clicking an element in the viewer selects the row; the card below
 * the table shows the element and corrects class, data points, observed element and status.
 */
export function ReviewView({
  plant,
  selectedKey,
  onSelect,
  focusToken,
  tab,
  onTabChange,
  onNext,
}: {
  plant: PlantModel
  selectedKey: string | null
  onSelect: (key: string | null) => void
  focusToken: number
  tab: SchematicTab
  onTabChange: (tab: SchematicTab) => void
  onNext: () => void
}) {
  const files = usePlantFiles(plant.id)
  const marks = useMemo(() => marksOf(plant), [plant])
  const selected = plant.elements.find((e) => e.key === selectedKey) ?? null

  return (
    <div className="flex min-h-0 flex-1 flex-col overflow-y-auto md:overflow-hidden">
      <ModelSummary plant={plant} onNext={onNext} />
      <OnlyInPdf plant={plant} onSelect={onSelect} />
      <div className="flex min-h-0 flex-1 flex-col md:flex-row">
        <div className="flex max-h-[70vh] min-h-[20rem] flex-col border-gray-200 bg-white md:max-h-none md:w-[44%] md:min-w-[26rem] md:border-r">
          <ElementTable elements={plant.elements} issues={plant.issues} selectedKey={selectedKey} onSelect={onSelect} />
          {selected && (
            <div className="max-h-[55%] shrink-0 overflow-y-auto border-t-2 border-primary bg-gray-50">
              <ElementEditor key={`${selected.key}/${plant.updatedAt ?? ''}`} plant={plant} element={selected} issues={plant.issues} onSelect={onSelect} />
            </div>
          )}
        </div>
        <div className="flex min-h-[28rem] min-w-0 flex-1 flex-col md:min-h-0">
          <SchematicViewer
            pdf={files.pdf}
            drawio={files.drawio}
            elements={plant.elements}
            selectedKey={selectedKey}
            onSelect={onSelect}
            marks={marks}
            focusToken={focusToken}
            tab={tab}
            onTabChange={onTabChange}
            title={`${plant.name || plant.plantKey} · Element in der Liste oder im Schema anklicken`}
          />
        </div>
      </div>
    </div>
  )
}
