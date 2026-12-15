// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useRef, useState } from 'react'
import { Route, Routes, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { backend, USE_MOCK } from './api/schema2graph'
import { BactwinPanel } from './components/BactwinPanel'
import { LocationPanel } from './components/LocationPanel'
import { MappingView } from './components/MappingView'
import { PlantList } from './components/PlantList'
import { PLANT_STATUS, type Step } from './components/review'
import { ReviewView } from './components/ReviewView'
import { WritePanel } from './components/WritePanel'
import ConsumptionProgressSnackbar from './features/ConsumptionProgress/ConsumptionProgressSnackbar'
import { selectionOf, type PluginProps } from './shared/pluginProps'
import { PluginShell } from './shared/PluginShell'
import { ErrorBox, Menu, Spinner } from './shared/ui'
import type { PlantModel } from './types'
import './index.css'

/** The steps of a plant, in the words of the use case (UC-9): check the model, locate, check and write, link. */
const STEPS: [Step, string][] = [
  ['review', 'Modell prüfen'],
  ['location', 'Ort wählen'],
  ['write', 'Prüfen & Schreiben'],
  ['bactwin', 'BACtwin verknüpfen'],
]

function saveFile(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = name
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/** Downloads the corrected drawio (overrides applied); fetched with the user's token. */
async function downloadCorrected(plant: PlantModel) {
  const xml = await backend.getDiagram(plant.id, true)
  saveFile(new Blob([xml], { type: 'application/xml' }), plant.drawioFileName.replace(/(\.drawio)?(\.xml)?$/i, '') + '.korrigiert.drawio')
}

/** Inline confirmation instead of window.confirm: what goes, and whether the written plant leaves the graph too. */
function RemoveConfirm({ plant, busy, onCancel, onConfirm }: { plant: PlantModel; busy: boolean; onCancel: () => void; onConfirm: (graph: boolean) => void }) {
  const [graph, setGraph] = useState(false)
  const written = plant.status === 'written'
  return (
    <div
      className="flex flex-wrap items-center gap-3 border-b border-red-200 bg-red-50 px-4 py-2.5 text-sm text-red-900"
      role="alertdialog"
      aria-label={`${plant.plantKey} entfernen`}
      onKeyDown={(e) => {
        if (e.key === 'Escape' && !busy) onCancel()
      }}
    >
      <div className="min-w-0 flex-1">
        <div className="font-medium">Anlage {plant.plantKey} aus Schema2Graph entfernen? PDF, Schema und alle Korrekturen gehen verloren.</div>
        {written && (
          <label className="mt-1 flex items-center gap-2">
            <input type="checkbox" checked={graph} onChange={(e) => setGraph(e.target.checked)} />
            Auch aus dem Gebäudegraph entfernen (alle Knoten der Anlage und ihre BACtwin-Verknüpfungen)
          </label>
        )}
      </div>
      <button type="button" autoFocus onClick={onCancel} disabled={busy} className="rounded-md border border-gray-300 bg-white px-2.5 py-1 font-medium text-gray-700 hover:bg-gray-50">
        Abbrechen
      </button>
      <button type="button" onClick={() => onConfirm(graph)} disabled={busy} className="rounded-md bg-red-600 px-2.5 py-1 font-medium text-white hover:bg-red-700 disabled:bg-red-300">
        {busy ? 'Wird entfernt…' : 'Entfernen'}
      </button>
    </div>
  )
}

function PlantPage({ plantId, onBack, select }: { plantId: string; onBack: () => void; select?: PluginProps['select'] }) {
  const qc = useQueryClient()
  const [params, setParams] = useSearchParams()
  const requested = params.get('step') as Step | null
  const step: Step = STEPS.some(([s]) => s === requested) ? requested! : 'review'
  const selectedKey = params.get('el')
  const [focusToken, setFocusToken] = useState(0)
  const [confirmRemove, setConfirmRemove] = useState(false)
  const fileInput = useRef<HTMLInputElement>(null)
  const plant = useQuery({ queryKey: ['plant', plantId], queryFn: () => backend.getPlant(plantId) })
  const remove = useMutation({
    mutationFn: (graph: boolean) => backend.deletePlant(plantId, graph),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['plants'] })
      onBack()
    },
  })
  const download = useMutation({ mutationFn: (fn: () => Promise<void>) => fn() })

  const replace = useMutation({
    mutationFn: (file: File) => backend.replaceDrawio(plantId, file),
    onSuccess: (model) => {
      qc.setQueryData(['plant', plantId], model)
      void qc.invalidateQueries({ queryKey: ['plants'] })
    },
  })

  const update = (next: Record<string, string | null>) => {
    const p = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value) p.set(key, value)
      else p.delete(key)
    }
    setParams(p, { replace: true })
  }
  const goTo = (s: Step) => update({ step: s === 'review' ? null : s })

  /** From the other steps: back to the review, zoomed to the element. */
  const show = (key: string) => {
    update({ step: null, el: key })
    setFocusToken((t) => t + 1)
  }

  if (plant.isLoading) return <Spinner label="Anlage wird geladen…" />
  if (plant.error || !plant.data) return <ErrorBox error={plant.error ?? 'Die Anlage gibt es nicht mehr.'} prefix="Anlage konnte nicht geladen werden" />
  const p = plant.data
  const [statusLabel, statusClass] = PLANT_STATUS[p.status] ?? [p.status, '']

  return (
    <>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2 border-b border-gray-200 bg-white px-4 py-2">
        <button type="button" onClick={onBack} className="text-sm text-primary hover:underline">
          ← Alle Anlagen
        </button>
        <h2 className="text-sm font-semibold text-gray-900" title={`Anlagenkennung ${p.plantKey}`}>
          {p.name || p.plantKey}
          {p.name && !p.name.includes(p.plantKey) && <span className="ml-1 font-normal text-gray-500">{p.plantKey}</span>}
        </h2>
        <span className={`rounded px-1.5 py-0.5 text-xs font-medium ${statusClass}`}>{statusLabel}</span>
        <nav className="flex flex-wrap gap-1 text-sm" aria-label="Schritte">
          {STEPS.map(([key, label], i) => (
            <button
              key={key}
              type="button"
              aria-current={step === key ? 'step' : undefined}
              onClick={() => goTo(key)}
              className={`flex items-center gap-1.5 rounded-md px-2.5 py-1 font-medium ${step === key ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`}
            >
              <span className={`flex h-5 w-5 items-center justify-center rounded-full text-[11px] ${step === key ? 'bg-primary text-white' : 'bg-gray-200 text-gray-700'}`}>{i + 1}</span>
              {label}
              {key === 'review' && p.openItemCount > 0 && (
                <span className="rounded-full bg-red-100 px-1.5 text-[11px] text-red-700" title={`${p.openItemCount} offene Punkte`}>
                  {p.openItemCount}
                </span>
              )}
              {key === 'location' && !p.location && <span className="text-red-600" title="Noch kein Ort gewählt">•</span>}
              {key === 'write' && p.status === 'written' && <span className="text-green-700" title="Im Gebäudegraph">✓</span>}
            </button>
          ))}
        </nav>
        <div className="ml-auto flex items-center gap-2 text-xs">
          {replace.isPending && <span className="text-gray-600">Neue Fassung wird eingelesen…</span>}
          {replace.isSuccess && !replace.isPending && <span className="text-green-700">Neue Fassung eingelesen, Korrekturen übernommen.</span>}
          <input
            ref={fileInput}
            type="file"
            accept=".drawio,.xml"
            className="hidden"
            aria-label="Neue Fassung des Schemas (drawio)"
            onChange={(e) => {
              const file = e.target.files?.[0]
              e.target.value = ''
              if (file) replace.mutate(file)
            }}
          />
          <Menu
            label="Weitere Aktionen"
            items={[
              { label: 'Neue Fassung des Schemas einlesen…', onSelect: () => fileInput.current?.click(), disabled: replace.isPending },
              { label: 'Korrigiertes Schema herunterladen (drawio)', onSelect: () => download.mutate(() => downloadCorrected(p)) },
              {
                label: 'Original-PDF herunterladen',
                onSelect: () => download.mutate(() => backend.getPdf(p.id).then((data) => saveFile(new Blob([data], { type: 'application/pdf' }), p.pdfFileName))),
              },
              { label: 'Anlage entfernen…', onSelect: () => setConfirmRemove(true), danger: true },
            ]}
          />
        </div>
      </div>
      {confirmRemove && <RemoveConfirm plant={p} busy={remove.isPending} onCancel={() => setConfirmRemove(false)} onConfirm={(graph) => remove.mutate(graph)} />}
      {remove.error && <ErrorBox error={remove.error} prefix="Nicht entfernt" />}
      {replace.error && <ErrorBox error={replace.error} prefix="Neue Fassung nicht eingelesen" />}
      {download.error && <ErrorBox error={download.error} prefix="Herunterladen fehlgeschlagen" />}
      {step === 'review' ? (
        <ReviewView
          plant={p}
          selectedKey={selectedKey}
          onSelect={(key) => {
            update({ el: key })
            // The element's node becomes the host's selection, so the viewers next to the app follow.
            const selection = selectionOf(key ? p.elements.find((e) => e.key === key) : null)
            if (selection) select?.(selection)
          }}
          focusToken={focusToken}
          tab={params.get('view') === 'pdf' ? 'pdf' : 'drawio'}
          onTabChange={(t) => update({ view: t === 'pdf' ? 'pdf' : null })}
          onNext={() => goTo(p.location ? 'write' : 'location')}
        />
      ) : (
        <main className="min-h-0 flex-1 overflow-y-auto bg-light">
          {step === 'location' ? (
            <LocationPanel plant={p} onNext={() => goTo('write')} />
          ) : step === 'write' ? (
            <WritePanel plant={p} onShow={show} onGoTo={goTo} selectedKey={selectedKey} select={select} />
          ) : (
            <BactwinPanel plant={p} onShow={show} onGoTo={goTo} />
          )}
        </main>
      )}
    </>
  )
}

/**
 * Menu entry "Schema2Graph" – exposed via module federation as ./Schema2GraphApp, mounted by the
 * host under /schema2graph. Plant list and upload; per plant: review, location, checks and
 * writing, BACtwin link; the mapping schematic → 223P. State in the query (?plant=&step=&el=, ?mapping=1).
 */
function Schema2GraphPage({ select }: Pick<PluginProps, 'select'>) {
  const [params, setParams] = useSearchParams()
  const plantId = params.get('plant')
  const showMapping = params.get('mapping') === '1'
  const open = (id: string | null) => setParams(id ? { plant: id } : {}, { replace: false })

  return (
    <>
      <header className="flex flex-wrap items-center gap-x-4 gap-y-1 border-b border-gray-200 bg-white px-4 py-2.5">
        <h1 className="text-base font-semibold text-gray-900">Schema2Graph</h1>
        <span className="text-xs text-gray-500">Anlagenschema (PDF) → Anlagengraph im Gebäudegraph</span>
        <button
          type="button"
          onClick={() => setParams(showMapping ? {} : { mapping: '1' })}
          aria-pressed={showMapping}
          className={`ml-auto rounded-md px-2.5 py-1 text-xs font-medium ${showMapping ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`}
          title="Welches Schemasymbol zu welchem Anlagenelement wird (ASHRAE 223P)"
        >
          Symbolzuordnung
        </button>
        {USE_MOCK && <span className="rounded bg-amber-100 px-2 py-0.5 text-xs text-amber-900">Beispieldaten (G318, ohne Server)</span>}
      </header>
      {showMapping ? (
        <main className="min-h-0 flex-1 overflow-y-auto bg-light">
          <MappingView onBack={() => setParams({})} />
        </main>
      ) : plantId ? (
        <PlantPage key={plantId} plantId={plantId} onBack={() => open(null)} select={select} />
      ) : (
        <main className="min-h-0 flex-1 overflow-y-auto bg-light">
          <PlantList onOpen={open} />
        </main>
      )}
    </>
  )
}

export default function Schema2GraphApp({ select }: PluginProps) {
  return (
    <PluginShell>
      <ConsumptionProgressSnackbar />
      <Routes>
        <Route path="/*" element={<Schema2GraphPage select={select} />} />
      </Routes>
    </PluginShell>
  )
}
