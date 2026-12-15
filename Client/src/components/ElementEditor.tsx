// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { FormEvent, ReactNode, useMemo, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import type { ElementPatch, ElementStatus, Issue, PlantElement, PlantModel } from '../types'
import { diffPatch, draftOf, parseBox, splitList, type Draft } from './review'
import { airPathOf, categoryOf, plainMessage, typeLabel } from '../shared/labels'
import { Disclosure, ErrorBox, Fields } from '../shared/ui'
import { isOpenItem, STATUS_BADGE, STATUS_LABELS } from '../viewer/marks'
import { btn } from '../shared/buttons'

const isSensor = (classes: string[]) => classes.some((c) => c.endsWith('Sensor'))

/** Names of the fields a review correction can change, for "korrigiert: …". */
const FIELD_LABELS: Record<string, string> = {
  classes: 'Anlagenklasse',
  name: 'Name',
  dataPoints: 'Datenpunkte',
  signals: 'Signalart',
  status: 'Status',
  container: 'Teil von',
  observes: 'Messort',
  actuates: 'Stellt',
  pdf: 'Stelle im PDF',
}

/** A small button that selects another element of the plant (and zooms the schematic to it). */
function ElementLink({ k, plant, onSelect }: { k: string; plant: PlantModel; onSelect: (key: string) => void }) {
  const el = plant.elements.find((e) => e.key === k)
  return (
    <button type="button" onClick={() => onSelect(k)} className="rounded bg-white px-1.5 py-0.5 text-primary ring-1 ring-gray-200 hover:bg-primary/5" title="Im Schema zeigen">
      {el?.name ?? k}
    </button>
  )
}

/**
 * One element of the plant, content first: name, what it is, its data points, where it measures or
 * what it actuates and where it sits in the air path. Corrections (PATCH /plants/{id}/elements/{key}:
 * class, name, data points, observed/actuated element, container, status, PDF position) and the
 * identifiers sit in collapsed sections; corrections are stored as overrides on top of the
 * interpretation of the schematic (ontology/schema-mapping.json), the uploaded drawio stays unchanged.
 */
export function ElementEditor({ plant, element, issues, onSelect }: { plant: PlantModel; element: PlantElement; issues: Issue[]; onSelect: (key: string) => void }) {
  const qc = useQueryClient()
  const [draft, setDraft] = useState<Draft>(() => draftOf(element))
  const patch = useMemo(() => diffPatch(element, draft), [element, draft])
  const dirty = Object.keys(patch).length > 0
  const save = useMutation({
    mutationFn: (p: ElementPatch) => backend.patchElement(plant.id, element.key, p),
    onSuccess: (model) => {
      qc.setQueryData(['plant', plant.id], model)
      void qc.invalidateQueries({ queryKey: ['plants'] })
      const updated = model.elements.find((e) => e.key === element.key)
      if (updated) setDraft(draftOf(updated))
    },
  })

  const set = (field: keyof Draft) => (e: { target: { value: string } }) => setDraft({ ...draft, [field]: e.target.value })
  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (dirty) save.mutate(patch)
  }

  const others = plant.elements.filter((e) => e.key !== element.key)
  const containers = plant.elements.filter((e) => e.classes.includes('Plant') || e.classes.includes('System'))
  const ownIssues = issues.filter((i) => i.elementKey === element.key)
  const classes = splitList(draft.classes, /\s+/)
  const isPlant = categoryOf(element) === 'plant'
  const path = airPathOf(plant.relations, element.key)
  const containerIsPlant = containers.some((c) => c.key === element.container && c.classes.includes('Plant'))

  const facts: [string, ReactNode][] = []
  if (element.dataPoints.length)
    facts.push([
      'Datenpunkte',
      <span className="flex flex-wrap gap-1">
        {element.dataPoints.map((d, i) => (
          <span key={d} className="rounded bg-white px-1.5 py-0.5 font-mono text-xs ring-1 ring-gray-200">
            {d}
            {element.signals.length === element.dataPoints.length && <span className="text-gray-500"> · {element.signals[i]}</span>}
          </span>
        ))}
      </span>,
    ])
  if (element.observes) facts.push(['Messort', <ElementLink k={element.observes} plant={plant} onSelect={onSelect} />])
  if (element.actuates) facts.push(['Stellt', <ElementLink k={element.actuates} plant={plant} onSelect={onSelect} />])
  if (element.container && !containerIsPlant) facts.push(['Teil von', <ElementLink k={element.container} plant={plant} onSelect={onSelect} />])
  if (path.before.length || path.after.length)
    facts.push([
      'Luftweg',
      <span className="flex flex-wrap items-center gap-1">
        {path.before.map((k) => (
          <ElementLink key={k} k={k} plant={plant} onSelect={onSelect} />
        ))}
        {path.before.length > 0 && <span className="text-gray-400">→</span>}
        <span className="font-medium">{element.name}</span>
        {path.after.length > 0 && <span className="text-gray-400">→</span>}
        {path.after.map((k) => (
          <ElementLink key={k} k={k} plant={plant} onSelect={onSelect} />
        ))}
      </span>,
    ])

  const keySelect = (field: 'observes' | 'actuates' | 'container', options: PlantElement[], label: string) => (
    <label className="flex flex-col gap-0.5">
      <span className="text-xs text-gray-500">{label}</span>
      <select value={draft[field]} onChange={set(field)} className="min-w-0 rounded-md border border-gray-300 px-1.5 py-1">
        <option value="">—</option>
        {options.map((o) => (
          <option key={o.key} value={o.key}>
            {o.name} ({typeLabel(o)})
          </option>
        ))}
      </select>
    </label>
  )

  return (
    <div className="space-y-2 p-3 text-sm">
      <div className="flex flex-wrap items-start gap-2">
        <div className="min-w-0 flex-1">
          <h3 className="font-semibold text-gray-900">{element.name}</h3>
          <div className="text-xs text-gray-500">{typeLabel(element)}</div>
        </div>
        <span className={`rounded px-1.5 py-0.5 text-[11px] font-medium ${STATUS_BADGE[element.status]}`}>{STATUS_LABELS[element.status]}</span>
      </div>
      {element.note && <div className="rounded bg-amber-50 px-2 py-1 text-xs text-amber-900">{plainMessage(element.note)}</div>}
      {ownIssues.map((i, n) => (
        <div key={n} className={`rounded px-2 py-1 text-xs ${i.severity === 'error' ? 'bg-red-50 text-red-800' : i.severity === 'warning' ? 'bg-amber-50 text-amber-900' : 'bg-gray-100 text-gray-600'}`}>
          {plainMessage(i.message)}
        </div>
      ))}
      {facts.length > 0 && <Fields rows={facts} />}

      {isOpenItem(element.status) && (
        <div className="flex flex-wrap items-center gap-2 rounded-md border border-red-200 bg-white px-2 py-1.5">
          <span className="min-w-0 flex-1 text-xs text-red-800">
            {element.status === 'check' ? 'Fachlich zu prüfen: stimmt die Zuordnung mit PDF und Schema überein?' : 'Das Symbol ist nicht in der Symbolbibliothek. Anlagenklasse eintragen oder ausschließen.'}
          </span>
          {element.status === 'check' && (
            <button type="button" disabled={save.isPending} onClick={() => save.mutate({ status: 'ok' })} className={btn.primary}>
              {save.isPending ? 'Speichert…' : 'Geprüft – passt'}
            </button>
          )}
        </div>
      )}
      {save.error && <ErrorBox error={save.error} prefix="Nicht gespeichert" />}

      <div className="space-y-1.5 border-t border-gray-200 pt-2">
        <Disclosure summary={element.overridden?.length ? `Element korrigieren (korrigiert: ${element.overridden.map((f) => FIELD_LABELS[f] ?? f).join(', ')})` : 'Element korrigieren'} defaultOpen={element.status === 'unclassified'}>
          <form onSubmit={submit} className="space-y-2">
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <label className="flex flex-col gap-0.5 sm:col-span-2">
                <span className="text-xs text-gray-500">Name</span>
                <input value={draft.name} onChange={set('name')} className="rounded-md border border-gray-300 px-2 py-1" />
              </label>
              <label className="flex flex-col gap-0.5 sm:col-span-2">
                <span className="text-xs text-gray-500">Anlagenklasse nach ASHRAE 223P – mehrere nur bei Sensoren, je Messgröße eine (z. B. TemperatureSensor HumiditySensor)</span>
                <input value={draft.classes} onChange={set('classes')} className="rounded-md border border-gray-300 px-2 py-1 font-mono text-xs" />
              </label>
              <label className="flex flex-col gap-0.5">
                <span className="text-xs text-gray-500">Datenpunkte (mit ; getrennt)</span>
                <input value={draft.dataPoints} onChange={set('dataPoints')} className="rounded-md border border-gray-300 px-2 py-1 font-mono text-xs" />
              </label>
              <label className="flex flex-col gap-0.5">
                <span className="text-xs text-gray-500">Signalart (mit ; getrennt)</span>
                <input value={draft.signals} onChange={set('signals')} className="rounded-md border border-gray-300 px-2 py-1 font-mono text-xs" placeholder="AI; DI+DO+AO" />
              </label>
              <label className="flex flex-col gap-0.5">
                <span className="text-xs text-gray-500">Status</span>
                <select value={draft.status} onChange={set('status')} className="rounded-md border border-gray-300 px-1.5 py-1">
                  {(Object.keys(STATUS_LABELS) as ElementStatus[]).map((s) => (
                    <option key={s} value={s}>
                      {STATUS_LABELS[s]}
                    </option>
                  ))}
                </select>
              </label>
              {!classes.includes('Plant') && (
                <label className="flex flex-col gap-0.5">
                  <span className="text-xs text-gray-500">Stelle im PDF (x; y; Breite; Höhe in pt, Seite {element.pdf?.page ?? 1})</span>
                  <input
                    value={draft.pdf}
                    onChange={set('pdf')}
                    className={`rounded-md border px-2 py-1 font-mono text-xs ${draft.pdf.trim() && !parseBox(draft.pdf, 1) ? 'border-red-400' : 'border-gray-300'}`}
                    placeholder="291.5; 487; 11; 35"
                    title="Rahmen im Original-PDF; der Tab „Original-PDF“ zoomt dorthin. Leeren = zurück zur berechneten Stelle."
                  />
                </label>
              )}
              {!classes.includes('Plant') && keySelect('container', containers, 'Teil von')}
              {isSensor(classes) && keySelect('observes', others, 'Messort (wo misst der Sensor?)')}
              {classes.some((c) => c === 'Actuator' || c === 'VariableFrequencyDrive') && keySelect('actuates', others, 'Stellt')}
            </div>
            <div className="flex items-center gap-2 pt-1">
              <button type="submit" disabled={!dirty || save.isPending} className={btn.primary}>
                {save.isPending ? 'Speichert…' : 'Übernehmen'}
              </button>
              <button type="button" disabled={!dirty} onClick={() => setDraft(draftOf(element))} className="rounded-md px-2 py-1 text-gray-600 hover:bg-gray-100 disabled:opacity-40">
                Verwerfen
              </button>
            </div>
          </form>
        </Disclosure>
        <Disclosure summary="Technische Details">
          <Fields
            rows={[
              ['Anlagenklasse (223P)', <code className="text-xs">{element.classes.join(', ') || '—'}</code>],
              ['Schlüssel / Zelle', `${element.key} / ${element.cellId}${element.labelCellId ? ` (Beschriftung ${element.labelCellId})` : ''}`],
              ['Regel der Symbolzuordnung', element.rule ?? '—'],
              ['Stelle im PDF', element.pdf ? `Seite ${element.pdf.page}: ${draftOf(element).pdf}` : 'nicht gefunden'],
              ['Knoten-ID', element.nodeId ? <code className="text-xs">{element.nodeId}</code> : isPlant ? '—' : 'wird beim Schreiben vergeben'],
              ...((element.nodeIds && element.nodeIds.length > 1 ? [['Weitere Knoten', <code className="text-xs">{element.nodeIds.slice(1).join(', ')}</code>]] : []) as [string, ReactNode][]),
            ]}
          />
        </Disclosure>
      </div>
    </div>
  )
}
