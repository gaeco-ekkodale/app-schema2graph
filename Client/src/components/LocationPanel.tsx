// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import type { BuildingTree, PlantModel, UseCase } from '../types'
import { btn } from '../shared/buttons'
import { locationLabel } from '../shared/labels'
import { Banner, Disclosure, ErrorBox, Fields, Hint, Intro, Section, Spinner } from '../shared/ui'

/** The use cases assigned to the app in PlatformConfig (GET /api/use-cases): the only ones it reads and writes. */
const useAssignedUseCases = () => useQuery({ queryKey: ['use-cases'], queryFn: backend.getUseCases })

/** Choice of the use case the plant is written to; shown only when several are assigned. */
function UseCasePicker({ useCases, selectedId, disabled, onSelect }: { useCases: UseCase[]; selectedId: string | null; disabled: boolean; onSelect: (id: string | null) => void }) {
  return (
    <label className="flex items-center gap-2 text-sm">
      <span className="text-gray-600">Use Case</span>
      <select
        className="min-w-48 rounded-md border border-gray-300 bg-white px-2 py-1.5 text-sm disabled:bg-gray-50"
        value={selectedId ?? ''}
        disabled={disabled}
        onChange={(e) => onSelect(e.target.value || null)}
        aria-label="Use Case auswählen"
      >
        <option value="">– Use Case wählen –</option>
        {useCases.map((u) => (
          <option key={u.id} value={u.id}>
            {u.name}
          </option>
        ))}
      </select>
    </label>
  )
}

/** Building selection in the graph of the use case (GET /api/buildings), like BACtwin: buildings with an IFC model first. */
export function BuildingPicker({ useCaseId, selectedId, onSelect }: { useCaseId: string; selectedId: string | null; onSelect: (id: string | null) => void }) {
  const { data, isLoading, error } = useQuery({ queryKey: ['buildings', useCaseId], queryFn: () => backend.getBuildings(useCaseId) })
  const withModel = (data ?? []).filter((b) => b.hasModel)
  const without = (data ?? []).filter((b) => !b.hasModel)
  const label = (b: { name: string | null; buildingCode: string | null }) => `${b.name ?? '(ohne Namen)'}${b.buildingCode ? ` · Code ${b.buildingCode}` : ''}`
  return (
    <label className="flex items-center gap-2 text-sm">
      <span className="text-gray-600">Gebäude</span>
      <select
        className="min-w-64 rounded-md border border-gray-300 bg-white px-2 py-1.5 text-sm disabled:bg-gray-50"
        value={selectedId ?? ''}
        disabled={isLoading || !!error}
        onChange={(e) => onSelect(e.target.value || null)}
        aria-label="Gebäude auswählen"
      >
        <option value="">{isLoading ? 'Lädt…' : error ? 'Gebäude konnten nicht geladen werden' : '– Gebäude wählen –'}</option>
        {withModel.length > 0 && (
          <optgroup label="Mit IFC-Modell">
            {withModel.map((b) => (
              <option key={b.id} value={b.id}>
                {label(b)}
              </option>
            ))}
          </optgroup>
        )}
        {without.length > 0 && (
          <optgroup label="Ohne IFC-Modell">
            {without.map((b) => (
              <option key={b.id} value={b.id}>
                {label(b)}
              </option>
            ))}
          </optgroup>
        )}
      </select>
    </label>
  )
}

function Row({ id, label, kind, depth, selected, onSelect, toggle }: { id: string; label: string; kind: string; depth: number; selected: boolean; onSelect: (id: string) => void; toggle?: ReactNode }) {
  return (
    <li role="treeitem" aria-selected={selected}>
      <div className={`flex items-center gap-1 pr-2 ${selected ? 'bg-primary/10 text-primary' : 'hover:bg-gray-100'}`} style={{ paddingLeft: `${0.5 + depth}rem` }}>
        {toggle ?? <span className="w-4" />}
        <button type="button" onClick={() => onSelect(id)} className="flex min-w-0 flex-1 items-center gap-1.5 py-1 text-left">
          <span className="rounded bg-gray-100 px-1 text-[10px] uppercase text-gray-500">{kind}</span>
          <span className="truncate">{label}</span>
        </button>
      </div>
    </li>
  )
}

function StoreyBranch({ storey, selectedId, onSelect }: { storey: BuildingTree['storeys'][number]; selectedId: string | null; onSelect: (id: string) => void }) {
  const [open, setOpen] = useState(storey.spaces.some((s) => s.id === selectedId))
  return (
    <>
      <Row
        id={storey.id}
        label={storey.name ?? 'Geschoss'}
        kind="Geschoss"
        depth={0}
        selected={selectedId === storey.id}
        onSelect={onSelect}
        toggle={
          storey.spaces.length ? (
            <button type="button" onClick={() => setOpen(!open)} className="w-4 text-gray-400" aria-label={open ? 'zuklappen' : 'aufklappen'}>
              {open ? '▾' : '▸'}
            </button>
          ) : undefined
        }
      />
      {open && (
        <li role="none">
          <ul role="group">
            {storey.spaces.map((sp) => (
              <Row key={sp.id} id={sp.id} label={`Raum ${sp.name ?? ''}`} kind="Raum" depth={1} selected={selectedId === sp.id} onSelect={onSelect} />
            ))}
          </ul>
        </li>
      )}
    </>
  )
}

/** IFC building → storeys → spaces of the graph (GET /api/buildings/{id}/tree). */
export function LocationTree({ tree, selectedId, onSelect }: { tree: BuildingTree; selectedId: string | null; onSelect: (id: string) => void }) {
  if (!tree.ifcBuildings.length)
    return <Hint>Für dieses Gebäude gibt es noch kein IFC-Modell im Gebäudegraph. Eine Anlage lässt sich nur an Gebäude, Geschosse oder Räume aus einem IFC-Modell hängen.</Hint>
  return (
    <ul className="py-1 text-sm" role="tree" aria-label="Gebäudestruktur">
      {tree.ifcBuildings.map((b) => (
        <Row key={b.id} id={b.id} label={b.name ?? 'IFC-Gebäude'} kind="Gebäude" depth={0} selected={selectedId === b.id} onSelect={onSelect} />
      ))}
      {tree.storeys.map((s) => (
        <StoreyBranch key={s.id} storey={s} selectedId={selectedId} onSelect={onSelect} />
      ))}
    </ul>
  )
}

/** Step "Ort wählen": where the plant is located (PUT /plants/{id}/location). Required for writing. */
export function LocationPanel({ plant, onNext }: { plant: PlantModel; onNext: () => void }) {
  const qc = useQueryClient()
  const assigned = useAssignedUseCases()
  const useCases = assigned.data?.useCases ?? []
  const listed = assigned.data?.listed ?? false
  const isAssigned = (id?: string | null) => !!id && useCases.some((u) => u.id === id)
  // A written plant keeps its use case; otherwise the one chosen, or the only one assigned.
  const fixed = !!plant.writtenAt && !!plant.useCaseId
  const [chosen, setChosen] = useState<string | null>(plant.useCaseId ?? null)
  const wanted = fixed ? plant.useCaseId! : isAssigned(chosen) ? chosen : useCases.length === 1 ? useCases[0].id : null
  const useCaseId = listed && isAssigned(wanted) ? wanted : null
  const nameOfUseCase = (id?: string | null) => useCases.find((u) => u.id === id)?.name ?? id
  const notAssigned = !!plant.useCaseId && listed && !isAssigned(plant.useCaseId)
  const [buildingId, setBuildingId] = useState<string | null>(null)
  const tree = useQuery({
    queryKey: ['tree', useCaseId, buildingId],
    queryFn: () => backend.getBuildingTree(buildingId!, useCaseId!),
    enabled: !!buildingId && !!useCaseId,
  })
  const save = useMutation({
    mutationFn: (nodeId: string) => backend.setLocation(plant.id, nodeId, useCaseId!),
    onSuccess: (model) => {
      qc.setQueryData(['plant', plant.id], model)
      void qc.invalidateQueries({ queryKey: ['plants'] })
    },
  })
  const name = plant.name || plant.plantKey

  return (
    <div className="mx-auto max-w-4xl space-y-4 p-4">
      <Intro>
        Wo steht die Anlage? Gebäude wählen und darin das Geschoss oder den Raum anklicken, zum Beispiel die Technikzentrale. Dort wird die Anlage im
        Gebäudegraph verortet – ohne Ort wird sie nicht geschrieben.
      </Intro>
      {plant.location ? (
        <Banner
          tone="ok"
          title={`${name} steht in: ${locationLabel(plant.location)}`}
          actions={
            <button type="button" onClick={onNext} className={btn.primary}>
              Weiter: Prüfen & Schreiben →
            </button>
          }
        >
          {plant.status === 'written' ? 'Ein anderer Ort wird beim nächsten Schreiben übernommen.' : 'Der Ort lässt sich jederzeit ändern.'}
          <div className="mt-1">
            <Disclosure summary="Technische Details">
              <Fields
                rows={[
                  ['Use Case', nameOfUseCase(plant.useCaseId) ?? '–'],
                  ['Klasse', plant.location.kind ?? plant.location.classificationIdentifier],
                  ['Knoten-ID', <code className="text-xs">{plant.location.nodeId}</code>],
                  ['Relation', <code className="text-xs">s223:hasPhysicalLocation</code>],
                ]}
              />
            </Disclosure>
          </div>
        </Banner>
      ) : (
        <Banner tone="warn" title="Noch kein Ort gewählt">
          Ohne Ort kann die Anlage nicht geschrieben werden.
        </Banner>
      )}
      {notAssigned && (
        <Banner tone="error" title="Der Use Case dieser Anlage ist Schema2Graph nicht zugewiesen">
          {fixed
            ? 'Die Anlage kann dort nicht mehr geschrieben werden. Die Zuordnung legt die Administration in PlatformConfig fest.'
            : 'Einen zugewiesenen Use Case wählen und den Ort darin neu setzen.'}
        </Banner>
      )}
      <Section
        title={plant.location ? 'Anderen Ort wählen' : 'Ort wählen'}
        actions={
          <div className="flex flex-wrap items-center gap-3">
            {listed && useCases.length > 1 && (
              <UseCasePicker
                useCases={useCases}
                selectedId={useCaseId}
                disabled={fixed}
                onSelect={(id) => {
                  setChosen(id)
                  setBuildingId(null)
                }}
              />
            )}
            {useCaseId && <BuildingPicker key={useCaseId} useCaseId={useCaseId} selectedId={buildingId} onSelect={setBuildingId} />}
          </div>
        }
      >
        {assigned.isLoading || (assigned.data && !listed) ? (
          <Spinner label="Zugewiesene Use Cases werden geladen…" />
        ) : assigned.error ? (
          <ErrorBox error={assigned.error} prefix="Use Cases konnten nicht geladen werden" />
        ) : useCases.length === 0 ? (
          <Hint>Schema2Graph ist noch kein Use Case zugewiesen. Die Administration legt in PlatformConfig fest, in welche Use Cases die App schreibt.</Hint>
        ) : fixed && notAssigned ? null : !useCaseId ? (
          <Hint>Zuerst rechts oben den Use Case wählen, in den die Anlage geschrieben wird.</Hint>
        ) : !buildingId ? (
          <Hint>Zuerst rechts oben das Gebäude auswählen. Gebäude mit IFC-Modell stehen oben.</Hint>
        ) : tree.isLoading ? (
          <Spinner label="Gebäudestruktur wird geladen…" />
        ) : tree.error ? (
          <ErrorBox error={tree.error} prefix="Gebäudestruktur konnte nicht geladen werden" />
        ) : tree.data ? (
          <div className="max-h-96 overflow-y-auto rounded border border-gray-100">
            <LocationTree tree={tree.data} selectedId={plant.location?.nodeId ?? null} onSelect={(id) => save.mutate(id)} />
          </div>
        ) : null}
        {save.isPending && <Spinner label="Ort wird gespeichert…" />}
        {save.error && <ErrorBox error={save.error} prefix="Ort nicht gespeichert" />}
      </Section>
    </div>
  )
}
