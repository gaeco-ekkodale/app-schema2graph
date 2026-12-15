// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useEffect, useMemo, useRef, useState } from 'react'
import type { ElementStatus, Issue, PlantElement } from '../types'
import { CATEGORY_LABELS, categoryOf, typeLabel, type ElementCategory } from '../shared/labels'
import { isOpenItem, STATUS_BADGE, STATUS_LABELS } from '../viewer/marks'
import { matchesQuery } from './review'

type StatusFilter = 'all' | 'open' | ElementStatus

/** Elements of the plant; the row of the selected element is scrolled into view. */
export function ElementTable({
  elements,
  issues,
  selectedKey,
  onSelect,
}: {
  elements: PlantElement[]
  issues: Issue[]
  selectedKey: string | null
  onSelect: (key: string) => void
}) {
  const [query, setQuery] = useState('')
  const [status, setStatus] = useState<StatusFilter>('all')
  const [category, setCategory] = useState<ElementCategory | ''>('')
  const selectedRow = useRef<HTMLTableRowElement>(null)

  const categories = useMemo(() => {
    const present = new Set(elements.map(categoryOf))
    return (Object.keys(CATEGORY_LABELS) as ElementCategory[]).filter((c) => present.has(c))
  }, [elements])
  const issueCount = useMemo(() => {
    const m = new Map<string, number>()
    issues.forEach((i) => i.elementKey && i.severity !== 'info' && m.set(i.elementKey, (m.get(i.elementKey) ?? 0) + 1))
    return m
  }, [issues])

  const rows = elements.filter(
    (e) =>
      (matchesQuery(e, query) || typeLabel(e).toLowerCase().includes(query.toLowerCase())) &&
      (!category || categoryOf(e) === category) &&
      (status === 'all' || (status === 'open' ? isOpenItem(e.status) : e.status === status)),
  )
  const openCount = elements.filter((e) => isOpenItem(e.status)).length

  useEffect(() => {
    selectedRow.current?.scrollIntoView({ block: 'nearest' })
  }, [selectedKey])

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <div className="flex flex-wrap items-center gap-2 border-b border-gray-200 p-2 text-sm">
        <input
          type="search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Suchen: Name, Art, Datenpunkt…"
          className="min-w-40 flex-1 rounded-md border border-gray-300 px-2 py-1"
          aria-label="Elemente filtern"
        />
        <select value={category} onChange={(e) => setCategory(e.target.value as ElementCategory | '')} className="rounded-md border border-gray-300 px-1.5 py-1" aria-label="Art">
          <option value="">Alle Arten</option>
          {categories.map((c) => (
            <option key={c} value={c}>
              {CATEGORY_LABELS[c][1]}
            </option>
          ))}
        </select>
        <select value={status} onChange={(e) => setStatus(e.target.value as StatusFilter)} className="rounded-md border border-gray-300 px-1.5 py-1" aria-label="Status">
          <option value="all">Jeder Status</option>
          <option value="open">Offene Punkte ({openCount})</option>
          {(Object.keys(STATUS_LABELS) as ElementStatus[]).map((s) => (
            <option key={s} value={s}>
              {STATUS_LABELS[s]}
            </option>
          ))}
        </select>
        <span className="text-xs text-gray-500" aria-live="polite">
          {rows.length === elements.length ? `${elements.length} Elemente` : `${rows.length} von ${elements.length}`}
        </span>
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto">
        {!rows.length ? (
          <p className="p-4 text-sm text-gray-500">Kein Element passt zu Suche und Filter.</p>
        ) : (
          <table className="w-full text-left text-sm">
            <thead className="sticky top-0 z-10 bg-gray-50 text-xs uppercase text-gray-500">
              <tr>
                <th className="px-2 py-1.5">Element</th>
                <th className="px-2">Datenpunkte</th>
                <th className="px-2">Status</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((e) => {
                const selected = e.key === selectedKey
                const n = issueCount.get(e.key) ?? 0
                return (
                  <tr
                    key={e.key}
                    ref={selected ? selectedRow : undefined}
                    aria-selected={selected}
                    onClick={() => onSelect(e.key)}
                    className={`cursor-pointer border-b border-gray-100 ${selected ? 'bg-primary/10' : 'hover:bg-gray-50'} ${e.status === 'excluded' ? 'text-gray-400' : ''}`}
                  >
                    <td className="px-2 py-1.5">
                      <div className="font-medium">{e.name}</div>
                      <div className="text-[11px] text-gray-500" title={`223P: ${e.classes.join(', ') || '—'}`}>
                        {typeLabel(e)}
                        {e.overridden?.length ? <span className="ml-1 rounded bg-secondary/40 px-1 text-primary">korrigiert</span> : null}
                        {!e.pdf && !e.pdfDataPoints.length && e.status !== 'excluded' && categoryOf(e) !== 'plant' && (
                          <span className="ml-1 text-amber-700" title="Die App hat keine Stelle im PDF gefunden">nicht im PDF verortet</span>
                        )}
                      </div>
                    </td>
                    <td className="px-2 text-xs">
                      {e.dataPoints.map((d, i) => (
                        <span key={d} className="mr-1 whitespace-nowrap rounded bg-gray-100 px-1">
                          {d}
                          {e.signals.length === e.dataPoints.length && <span className="text-gray-500"> · {e.signals[i]}</span>}
                        </span>
                      ))}
                      {e.signals.length !== e.dataPoints.length && e.signals.length > 0 && <span className="text-gray-500">{e.signals.join(', ')}</span>}
                    </td>
                    <td className="px-2">
                      <span className={`whitespace-nowrap rounded px-1.5 py-0.5 text-[11px] font-medium ${STATUS_BADGE[e.status]}`}>{STATUS_LABELS[e.status]}</span>
                      {n > 0 && (
                        <span className="ml-1 text-[11px] font-semibold text-red-700" title={`${n} Hinweis(e) der Prüfung`}>
                          {n}!
                        </span>
                      )}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        )}
      </div>
    </div>
  )
}
