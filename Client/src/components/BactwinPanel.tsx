// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import type { BactwinCandidate, BactwinPair, PlantModel } from '../types'
import { plural } from '../shared/labels'
import { Banner, ErrorBox, Intro, Section, Spinner } from '../shared/ui'
import { btn } from '../shared/buttons'
import type { Step } from './review'

const candidateLabel = (c: BactwinCandidate) => `${c.name ?? c.nodeId}${c.description ? ` – ${c.description}` : ''}`

/**
 * Step "BACtwin": link the data points of the plant to the BACtwin data points of its building
 * (mont:BACtwinDataPoint —mont:isAbout→ s223:Property). Matches come from the service; ambiguous
 * and unmatched data points can be paired by hand. Only relations are written, no BACtwin node.
 */
export function BactwinPanel({ plant, onShow, onGoTo }: { plant: PlantModel; onShow: (key: string) => void; onGoTo: (step: Step) => void }) {
  const qc = useQueryClient()
  const match = useQuery({ queryKey: ['bactwin', plant.id], queryFn: () => backend.getBactwin(plant.id), enabled: plant.status === 'written' })
  const [pairs, setPairs] = useState<Record<string, string>>({})
  const link = useMutation({
    mutationFn: (p: BactwinPair[]) => backend.linkBactwin(plant.id, p),
    onSuccess: () => {
      setPairs({})
      void qc.invalidateQueries({ queryKey: ['bactwin', plant.id] })
    },
  })

  const nameOf = (key: string) => plant.elements.find((e) => e.key === key)?.name ?? key
  const intro = (
    <Intro>
      Verknüpft die Datenpunkte der Anlage (etwa L11) mit den BACtwin-Datenpunkten der Gebäudeautomation im selben Gebäude. So gehören Messwert und
      Anlagenelement zusammen; am BACtwin-Datenpunkt selbst ändert sich nichts. Dieser Schritt ist optional.
    </Intro>
  )
  if (plant.status !== 'written')
    return (
      <div className="mx-auto max-w-5xl space-y-4 p-4">
        {intro}
        <Banner
          tone="neutral"
          title="Erst schreiben, dann verknüpfen"
          actions={
            <button type="button" onClick={() => onGoTo('write')} className={btn.secondary}>
              Zu Prüfen & Schreiben
            </button>
          }
        >
          Die Verknüpfung mit BACtwin ist möglich, sobald die Anlage im Gebäudegraph steht.
        </Banner>
      </div>
    )
  if (match.isLoading) return <Spinner label="BACtwin-Datenpunkte werden abgeglichen…" />
  if (match.error) return <ErrorBox error={match.error} prefix="Abgleich mit BACtwin fehlgeschlagen" />
  const m = match.data
  if (!m) return null

  const manual: BactwinPair[] = Object.entries(pairs)
    .filter(([, id]) => id)
    .map(([dataPointId, bactwinNodeId]) => ({ dataPointId, bactwinNodeId }))
  const toLink = m.matched.filter((x) => !x.linked).length

  const picker = (dp: string, options: BactwinCandidate[]) => (
    <select value={pairs[dp] ?? ''} onChange={(e) => setPairs({ ...pairs, [dp]: e.target.value })} className="max-w-md rounded-md border border-gray-300 px-1.5 py-0.5 text-xs" aria-label={`BACtwin-Datenpunkt für ${dp}`}>
      <option value="">– von Hand zuordnen –</option>
      {options.map((c) => (
        <option key={c.nodeId} value={c.nodeId}>
          {candidateLabel(c)}
        </option>
      ))}
    </select>
  )

  return (
    <div className="mx-auto max-w-5xl space-y-4 p-4">
      {intro}
      <Section
        title={`Eindeutig gefunden (${m.matched.length})`}
        actions={
          <button
            type="button"
            disabled={link.isPending || (!toLink && !manual.length)}
            onClick={() => link.mutate(manual)}
            className={btn.primary}
          >
            {link.isPending ? 'Wird verknüpft…' : `${plural(toLink + manual.length, 'Datenpunkt', 'Datenpunkte')} verknüpfen`}
          </button>
        }
      >
        {link.data && (
          <p className="mb-2 text-sm text-green-700" role="status">
            {plural(link.data.linked, 'Datenpunkt', 'Datenpunkte')} mit BACtwin verknüpft{link.data.unchanged ? `, ${link.data.unchanged} schon vorher` : ''}.
          </p>
        )}
        {link.error && <ErrorBox error={link.error} prefix="Verknüpfen fehlgeschlagen" />}
        {!m.matched.length ? (
          <p className="text-sm text-gray-500">Für keinen Datenpunkt gibt es genau einen passenden BACtwin-Datenpunkt.</p>
        ) : (
          <table className="w-full text-left text-sm">
            <thead className="text-xs uppercase text-gray-500">
              <tr>
                <th className="py-1 pr-2">Datenpunkt</th>
                <th className="pr-2">Element</th>
                <th className="pr-2">BACtwin-Datenpunkt</th>
                <th>Stand</th>
              </tr>
            </thead>
            <tbody>
              {m.matched.map((x) => (
                <tr key={x.dataPointId} className="border-t border-gray-100">
                  <td className="py-1 pr-2 font-mono">{x.dataPointId}</td>
                  <td className="pr-2">
                    <button type="button" onClick={() => onShow(x.elementKey)} className="text-primary hover:underline">
                      {nameOf(x.elementKey)}
                    </button>
                  </td>
                  <td className="pr-2 text-xs">{x.bactwinName ?? x.bactwinNodeId}</td>
                  <td className="text-xs">{x.linked ? <span className="text-green-700">verknüpft</span> : <span className="text-amber-700">noch nicht verknüpft{x.manual ? ' (von Hand gewählt)' : ''}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Section>

      <Section title={`Mehrere Kandidaten (${m.ambiguous.length})`}>
        {!m.ambiguous.length ? (
          <p className="text-sm text-gray-500">Keine.</p>
        ) : (
          <ul className="space-y-1 text-sm">
            {m.ambiguous.map((x) => (
              <li key={x.dataPointId} className="flex flex-wrap items-center gap-2">
                <span className="w-14 font-mono">{x.dataPointId}</span>
                <button type="button" onClick={() => onShow(x.elementKey)} className="min-w-24 text-left text-primary hover:underline">
                  {nameOf(x.elementKey)}
                </button>
                {picker(x.dataPointId, x.candidates)}
                <span className="text-xs text-gray-500">{x.candidates.length} passende BACtwin-Datenpunkte – den richtigen wählen</span>
              </li>
            ))}
          </ul>
        )}
      </Section>

      <Section title={`Ohne Treffer (${m.unmatched.length})`}>
        {!m.unmatched.length ? (
          <p className="text-sm text-gray-500">Keine.</p>
        ) : (
          <ul className="space-y-1 text-sm">
            {m.unmatched.map((x) => (
              <li key={x.dataPointId} className="flex flex-wrap items-center gap-2">
                <span className="w-14 font-mono">{x.dataPointId}</span>
                <button type="button" onClick={() => onShow(x.elementKey)} className="min-w-24 text-left text-primary hover:underline">
                  {nameOf(x.elementKey)}
                </button>
                {m.candidates.length ? picker(x.dataPointId, m.candidates) : <span className="text-xs text-gray-500">keine BACtwin-Datenpunkte im Gebäude</span>}
              </li>
            ))}
          </ul>
        )}
      </Section>
    </div>
  )
}
