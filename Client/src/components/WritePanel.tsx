// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { type ReactNode, useEffect } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import { ApiError } from '../api/client'
import type { PlantModel, ValidationResult } from '../types'
import type { PluginProps } from '../shared/pluginProps'
import { categoryOf, locationLabel, planSummary, plural } from '../shared/labels'
import { Banner, Disclosure, ErrorBox, Fields, Intro, Section, Spinner } from '../shared/ui'
import { btn } from '../shared/buttons'
import { findingsOf, type Finding } from './findings'
import type { Step } from './review'

function FindingRow({ f, onShow, onGoTo }: { f: Finding; onShow: (key: string) => void; onGoTo: (step: Step) => void }) {
  const tone = f.severity === 'error' ? 'bg-red-50 text-red-900' : f.severity === 'warning' ? 'bg-amber-50 text-amber-900' : 'bg-gray-50 text-gray-700'
  return (
    <li className={`rounded px-2 py-1.5 text-sm ${tone}`}>
      <div className="flex flex-wrap items-start gap-2">
        <span className="min-w-0 flex-1">{f.text}</span>
        {f.elementKey ? (
          <button type="button" onClick={() => onShow(f.elementKey!)} className="shrink-0 text-xs font-medium text-primary hover:underline">
            Im Schema zeigen
          </button>
        ) : f.step ? (
          <button type="button" onClick={() => onGoTo(f.step!)} className="shrink-0 text-xs font-medium text-primary hover:underline">
            {f.step === 'location' ? 'Ort wählen' : 'Zum Modell'}
          </button>
        ) : null}
      </div>
      {f.detail && (
        <div className="mt-0.5 text-xs opacity-80">
          <Disclosure summary="Technische Details">
            <Fields
              rows={[
                ['Meldung', f.detail.message],
                ['Regel (Shape)', <code className="text-xs">{f.detail.shape}</code>],
                ...((f.detail.path ? [['Pfad', <code className="text-xs">{f.detail.path}</code>]] : []) as [string, ReactNode][]),
                ['Knoten', <code className="text-xs">{f.detail.focus}</code>],
              ]}
            />
          </Disclosure>
        </div>
      )}
    </li>
  )
}

/** Blocking findings in view, hints collapsed. */
export function ValidationList({
  result,
  plant,
  onShow,
  onGoTo,
}: {
  result: Pick<ValidationResult, 'issues' | 'violations'>
  plant: Pick<PlantModel, 'elements'>
  onShow: (key: string) => void
  onGoTo: (step: Step) => void
}) {
  const findings = findingsOf(result, plant)
  const blocking = findings.filter((f) => f.severity === 'error')
  const hints = findings.filter((f) => f.severity !== 'error')
  return (
    <div className="space-y-3">
      {blocking.length > 0 && (
        <ul className="space-y-1" aria-label="Verhindert das Schreiben">
          {blocking.map((f, i) => (
            <FindingRow key={i} f={f} onShow={onShow} onGoTo={onGoTo} />
          ))}
        </ul>
      )}
      {hints.length > 0 && (
        <Disclosure summary={`${plural(hints.length, 'Hinweis', 'Hinweise')} – blockieren das Schreiben nicht`}>
          <ul className="space-y-1">
            {hints.map((f, i) => (
              <FindingRow key={i} f={f} onShow={onShow} onGoTo={onGoTo} />
            ))}
          </ul>
        </Disclosure>
      )}
    </div>
  )
}

/** Detail of a 422 from POST /write: issues and violations that blocked it. */
function blockedDetail(error: unknown): Pick<ValidationResult, 'issues' | 'violations'> | null {
  if (!(error instanceof ApiError) || error.status !== 422 || !error.detail || typeof error.detail !== 'object') return null
  const d = error.detail as Partial<ValidationResult>
  return { issues: d.issues ?? [], violations: d.violations ?? [] }
}

const formatTime = (iso?: string | null) => (iso ? new Date(iso).toLocaleString('de-DE') : '—')

/**
 * Step "Prüfen & Schreiben": all checks incl. the 223P rules (POST /validate), the planned changes
 * (GET /plan), writing (POST /write) and the result in the building graph. A write is confirmed once
 * its batch is on the state topic; the plant is reloaded when the progress hub reports the graph
 * read, not on a timer.
 */
export function WritePanel({
  plant,
  onShow,
  onGoTo,
  selectedKey,
  select,
}: {
  plant: PlantModel
  onShow: (key: string) => void
  onGoTo: (step: Step) => void
  /** Element selected in the review: "Im Gebäudegraph zeigen" selects its node. */
  selectedKey?: string | null
  select?: PluginProps['select']
}) {
  const qc = useQueryClient()
  const validate = useMutation({ mutationFn: () => backend.validate(plant.id) })
  const plan = useQuery({ queryKey: ['plan', plant.id, plant.updatedAt], queryFn: () => backend.getPlan(plant.id) })
  const write = useMutation({
    mutationFn: () => backend.write(plant.id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['plant', plant.id] })
      void qc.invalidateQueries({ queryKey: ['plan', plant.id] })
      void qc.invalidateQueries({ queryKey: ['plants'] })
    },
  })

  // Check on open
  const { mutate: runValidation } = validate
  useEffect(() => runValidation(), [plant.id, plant.updatedAt, runValidation])

  const name = plant.name || plant.plantKey
  const blocked = blockedDetail(write.error)
  const state = plant.write
  const written = plant.status === 'written'
  const summary = plan.data ? planSummary(plan.data) : null
  const nothingToDo = !!summary && written && summary.created + summary.changed + summary.deleted + summary.relations === 0
  const blocking = validate.data ? findingsOf(validate.data, plant).filter((f) => f.severity === 'error').length : 0

  // The node "Im Gebäudegraph zeigen" selects: the element chosen in the review, else the plant itself.
  const focus =
    plant.elements.find((e) => e.key === selectedKey && e.nodeId) ?? plant.elements.find((e) => categoryOf(e) === 'plant' && e.nodeId) ?? plant.elements.find((e) => e.nodeId)

  return (
    <div className="mx-auto max-w-5xl space-y-4 p-4">
      <Intro>
        Vor dem Schreiben prüft die App die ganze Anlage: offene Punkte, Ort und die Anlagenregeln nach ASHRAE 223P. Geschrieben wird die Anlage in einem Zug;
        erneutes Schreiben aktualisiert sie, statt sie zu verdoppeln.
      </Intro>

      {validate.isPending && !validate.data ? (
        <Spinner label="Anlagenregeln werden geprüft…" />
      ) : validate.error ? (
        <ErrorBox error={validate.error} prefix="Prüfung fehlgeschlagen" />
      ) : validate.data ? (
        <div className="space-y-2">
          <Banner
            tone={validate.data.ok ? 'ok' : 'error'}
            title={validate.data.ok ? 'Prüfung der Anlagenregeln bestanden' : `Noch nicht bereit: ${plural(blocking, 'Punkt verhindert', 'Punkte verhindern')} das Schreiben`}
            actions={
              <button type="button" onClick={() => validate.mutate()} disabled={validate.isPending} className={btn.secondary}>
                {validate.isPending ? 'Prüft…' : 'Erneut prüfen'}
              </button>
            }
          >
            {validate.data.ok
              ? `${name} ist vollständig, verortet und regelkonform – bereit zum Schreiben.`
              : 'Die Punkte unten klären; ein Klick führt zum betroffenen Element oder Schritt.'}
          </Banner>
          <ValidationList result={validate.data} plant={plant} onShow={onShow} onGoTo={onGoTo} />
        </div>
      ) : null}

      <Section title={written ? 'Anlage erneut schreiben' : 'In den Gebäudegraph schreiben'}>
        <div className="space-y-3 text-sm">
          {plan.isLoading ? (
            <Spinner label="Änderungen werden berechnet…" />
          ) : plan.error ? (
            <ErrorBox error={plan.error} prefix="Änderungen konnten nicht berechnet werden" />
          ) : summary ? (
            <p className="text-gray-700">
              {nothingToDo
                ? 'Keine Änderungen seit dem letzten Schreiben – die Anlage ist im Gebäudegraph aktuell.'
                : `Das Schreiben legt ${plural(summary.created, 'Knoten', 'Knoten')} an${summary.changed ? `, ändert ${summary.changed}` : ''}${summary.deleted ? `, entfernt ${summary.deleted}` : ''} und setzt ${plural(summary.relations, 'Verbindung', 'Verbindungen')}${plant.location ? ` – verortet in ${locationLabel(plant.location)}` : ''}.`}
            </p>
          ) : null}
          <div className="flex flex-wrap items-center gap-3">
            <button type="button" onClick={() => write.mutate()} disabled={write.isPending || validate.data?.ok === false} className={btn.primary}>
              {write.isPending ? 'Wird geschrieben…' : written ? 'Erneut schreiben' : 'Anlage in den Gebäudegraph schreiben'}
            </button>
            {validate.data?.ok === false && <span className="text-xs text-gray-500">Erst die Punkte oben klären.</span>}
            {write.data?.status === 'unchanged' && <span className="text-green-700">Keine Änderung – die Anlage war schon aktuell.</span>}
          </div>
          {blocked ? (
            <div>
              <p className="mb-1 font-medium text-red-800">Schreiben abgelehnt:</p>
              <ValidationList result={blocked} plant={plant} onShow={onShow} onGoTo={onGoTo} />
            </div>
          ) : (
            write.error && <ErrorBox error={write.error} prefix="Schreiben fehlgeschlagen" />
          )}
          {plan.data && plan.data.events.length > 0 && (
            <Disclosure summary={`Technische Details: geplante Änderungen (${plan.data.events.length})`}>
              <ul className="max-h-64 overflow-y-auto font-mono text-xs">
                {plan.data.events.map((e, i) => (
                  <li key={i} className="truncate">
                    {e.type} {e.elementKey ? `[${e.elementKey}] ` : ''}
                    {e.type.startsWith('node')
                      ? `${e.classificationIdentifier?.split('#').pop() ?? ''} ${e.name ?? ''} ${e.nodeId ?? ''}`
                      : `${e.subject} –${e.propertyUri?.split('#').pop()}→ ${e.object}`}
                  </li>
                ))}
              </ul>
            </Disclosure>
          )}
        </div>
      </Section>

      {state && state.status !== 'none' && (
        <div className="space-y-2">
          {state.status === 'pending' ? (
            <Banner tone="neutral" title="Wird in den Gebäudegraph übernommen…">
              <Spinner label="Die Plattform bestätigt die Übernahme meist nach wenigen Sekunden." />
            </Banner>
          ) : state.status === 'confirmed' ? (
            <Banner
              tone="ok"
              title={`${name} steht im Gebäudegraph`}
              actions={
                <>
                  {select && focus?.nodeId && (
                    <button
                      type="button"
                      onClick={() => select({ nodeId: focus.nodeId! }, { showViewers: true })}
                      className={btn.primary}
                      title={`Wählt „${focus.name}“ in gaeco aus und öffnet den Viewer „Schema“`}
                    >
                      Im Gebäudegraph zeigen
                    </button>
                  )}
                  <button type="button" onClick={() => onGoTo('bactwin')} className={btn.secondary}>
                    Weiter: BACtwin verknüpfen
                  </button>
                </>
              }
            >
              {plant.location ? `Verortet in ${locationLabel(plant.location)}. ` : ''}
              {state.nodeCount ? `${state.confirmedNodes} von ${plural(state.nodeCount, 'Knoten', 'Knoten')} sichtbar. ` : ''}
              Jeder Knoten der Anlage zeigt im Viewer „Schema“ seine Stelle im Schema und im Original-PDF.
            </Banner>
          ) : (
            <Banner tone="error" title="Schreiben fehlgeschlagen">
              Die Anlage wurde nicht übernommen. Bitte erneut schreiben; hilft das nicht, die Administration informieren.
            </Banner>
          )}
          {state.conflicts > 0 && (
            <p className="text-xs text-amber-800">
              {plural(state.conflicts, 'Konflikt', 'Konflikte')} mit Daten aus anderen Quellen – sie werden im Plugin „Event Router“ gelöst.
            </p>
          )}
          <Disclosure summary="Technische Details zum Schreiben">
            <Fields
              rows={[
                ['Status', state.status === 'pending' ? 'wartet auf Bestätigung' : state.status === 'confirmed' ? 'bestätigt' : 'fehlgeschlagen'],
                ['Gesendet', formatTime(state.sentAt)],
                ['Bestätigt', formatTime(state.confirmedAt)],
                ['Ereignisse', state.events],
                ['Im Graph sichtbar', `${state.confirmedNodes} von ${state.nodeCount} Knoten`],
                ['Offene Konflikte', state.conflicts],
                ['Batch', state.batchId ? <code className="text-xs">{state.batchId}</code> : '—'],
              ]}
            />
            {state.status === 'pending' && (
              <p className="mt-1 text-xs text-gray-500">Bleibt die Bestätigung aus, hat der Event Router den Batch abgelehnt; die Gründe stehen im Plugin „Event Router“.</p>
            )}
          </Disclosure>
        </div>
      )}
    </div>
  )
}
