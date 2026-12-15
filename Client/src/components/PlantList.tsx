// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { FormEvent, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import type { PlantSummary } from '../types'
import { PLANT_STATUS } from './review'
import { ErrorBox, Intro, Section, Spinner } from '../shared/ui'
import { btn } from '../shared/buttons'

const formatDate = (iso?: string | null) => (iso ? new Date(iso).toLocaleString('de-DE', { dateStyle: 'short', timeStyle: 'short' }) : '—')

/** The way through the app in four steps, for the start page. */
const FLOW: [string, string][] = [
  ['Einlesen', 'Schema-PDF und nachgezeichnetes Schema hochladen'],
  ['Modell prüfen', 'Erkannte Elemente neben dem PDF prüfen, offene Punkte klären'],
  ['Ort wählen', 'Gebäude, Geschoss oder Raum der Anlage festlegen'],
  ['Schreiben', 'Anlagenregeln prüfen, Anlage in den Gebäudegraph schreiben'],
]

/** Start page: what the app does, the plants read in so far (GET /plants) and the upload (POST /plants). */
export function PlantList({ onOpen }: { onOpen: (id: string) => void }) {
  const plants = useQuery({ queryKey: ['plants'], queryFn: backend.listPlants })
  const hasPlants = !!plants.data?.length

  return (
    <div className="mx-auto max-w-6xl space-y-4 p-4">
      <div className="space-y-3">
        <Intro>
          Anlagen der Haustechnik, etwa eine Lüftungsanlage, sind im Bestand oft nur als Schema-PDF dokumentiert. Schema2Graph macht daraus
          einen Anlagengraph: Komponenten, Luftwege, Sensoren, Aktoren und Datenpunkte, verortet im Gebäude und mit dem Original-PDF verknüpft.
        </Intro>
        <ol className="grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-4">
          {FLOW.map(([title, text], i) => (
            <li key={title} className="flex gap-2 rounded-md border border-gray-200 bg-white px-3 py-2">
              <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary">{i + 1}</span>
              <span>
                <span className="block font-medium text-gray-900">{title}</span>
                <span className="block text-xs text-gray-500">{text}</span>
              </span>
            </li>
          ))}
        </ol>
      </div>

      {plants.isLoading ? (
        <Spinner label="Anlagen werden geladen…" />
      ) : plants.error ? (
        <ErrorBox error={plants.error} prefix="Anlagen konnten nicht geladen werden" />
      ) : hasPlants ? (
        <Section title="Eingelesene Anlagen">
          <p className="mb-2 text-sm text-gray-500">Eine Anlage anklicken, um sie zu prüfen und zu schreiben.</p>
          <PlantTable plants={plants.data!} onOpen={onOpen} />
        </Section>
      ) : null}

      <UploadForm onCreated={onOpen} first={!plants.isLoading && !plants.error && !hasPlants} />
    </div>
  )
}

function PlantTable({ plants, onOpen }: { plants: PlantSummary[]; onOpen: (id: string) => void }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-sm">
        <thead className="border-b border-gray-200 text-xs uppercase text-gray-500">
          <tr>
            <th className="py-1.5 pr-3">Anlage</th>
            <th className="pr-3">Stand</th>
            <th className="hidden pr-3 sm:table-cell">Elemente</th>
            <th className="pr-3">Offen</th>
            <th className="hidden pr-3 md:table-cell">Ort</th>
            <th className="hidden pr-3 md:table-cell">Geändert</th>
          </tr>
        </thead>
        <tbody>
          {plants.map((p) => {
            const [label, cls] = PLANT_STATUS[p.status] ?? [p.status, 'bg-gray-100']
            return (
              <tr key={p.id} className="cursor-pointer border-b border-gray-100 hover:bg-primary/5" onClick={() => onOpen(p.id)}>
                <td className="py-2 pr-3">
                  <button
                    type="button"
                    onClick={(e) => {
                      e.stopPropagation()
                      onOpen(p.id)
                    }}
                    className="text-left font-medium text-gray-900 hover:text-primary hover:underline"
                  >
                    {p.name || p.plantKey}
                  </button>
                  <div className="text-xs text-gray-500" title={`${p.pdfFileName} · ${p.drawioFileName}`}>
                    Kennung {p.plantKey} · {p.pdfFileName}
                  </div>
                </td>
                <td className="pr-3">
                  <span className={`whitespace-nowrap rounded px-1.5 py-0.5 text-xs font-medium ${cls}`}>{label}</span>
                </td>
                <td className="hidden pr-3 sm:table-cell">{p.elementCount}</td>
                <td className={`pr-3 ${p.openItemCount ? 'font-semibold text-red-700' : 'text-gray-500'}`}>{p.openItemCount || '–'}</td>
                <td className="hidden pr-3 md:table-cell">{p.locationName ?? <span className="text-gray-400">noch nicht gewählt</span>}</td>
                <td className="hidden pr-3 text-xs text-gray-500 md:table-cell">{formatDate(p.writtenAt ?? p.updatedAt ?? p.createdAt)}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

function UploadForm({ onCreated, first }: { onCreated: (id: string) => void; first: boolean }) {
  const qc = useQueryClient()
  const [pdf, setPdf] = useState<File | null>(null)
  const [drawio, setDrawio] = useState<File | null>(null)
  const [plantKey, setPlantKey] = useState('')
  const create = useMutation({
    mutationFn: () => backend.createPlant({ pdf: pdf!, drawio: drawio!, plantKey: plantKey.trim() || undefined }),
    onSuccess: (p) => {
      void qc.invalidateQueries({ queryKey: ['plants'] })
      onCreated(p.id)
    },
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (pdf && drawio) create.mutate()
  }

  return (
    <Section title={first ? 'Erste Anlage einlesen' : 'Neue Anlage einlesen'}>
      <form onSubmit={submit} className="space-y-3 text-sm">
        <p className="text-gray-600">
          {first && 'Noch keine Anlage eingelesen. '}
          Das Schema-PDF ist die Originalquelle. Dazu gehört dasselbe Schema als drawio, nachgezeichnet mit den Symbolen der Bibliothek „gaeco RLT“. Die App
          erkennt daraus die Elemente der Anlage und findet jedes im PDF wieder.
        </p>
        <div className="grid gap-3 md:grid-cols-3">
          <label className="flex flex-col gap-1">
            <span className="text-gray-700">Schema-PDF (Original)</span>
            <input type="file" accept="application/pdf,.pdf" onChange={(e) => setPdf(e.target.files?.[0] ?? null)} aria-label="Schema-PDF" />
          </label>
          <label className="flex flex-col gap-1">
            <span className="text-gray-700">Nachgezeichnetes Schema (drawio)</span>
            <input type="file" accept=".drawio,.xml,application/xml" onChange={(e) => setDrawio(e.target.files?.[0] ?? null)} aria-label="Schema als drawio-Datei" />
          </label>
          <label className="flex flex-col gap-1">
            <span className="text-gray-700">Anlagenkennung (optional)</span>
            <input
              value={plantKey}
              onChange={(e) => setPlantKey(e.target.value)}
              placeholder="aus dem Plankopf, z. B. G318"
              className="rounded-md border border-gray-300 px-2 py-1.5"
              pattern="[A-Za-z0-9_\-]*"
              title="Buchstaben, Ziffern, _ und -"
            />
          </label>
        </div>
        <div className="flex flex-wrap items-center gap-3">
          <button type="submit" disabled={!pdf || !drawio || create.isPending} className={btn.primary}>
            {create.isPending ? 'Wird eingelesen…' : 'Einlesen und prüfen'}
          </button>
          <span className="text-xs text-gray-500">
            {!pdf || !drawio ? 'Erst beide Dateien wählen.' : 'Gleiche Kennung, gleiche Anlage: erneutes Schreiben aktualisiert sie, statt sie zu verdoppeln.'}
          </span>
        </div>
        {create.error && <ErrorBox error={create.error} prefix="Einlesen fehlgeschlagen" />}
      </form>
    </Section>
  )
}
