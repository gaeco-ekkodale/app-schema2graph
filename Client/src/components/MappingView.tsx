// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQuery } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'
import { parseStyle } from '../drawio/parse'
import { decodeStencil, renderStencil, stencilArgument } from '../drawio/stencil'
import { classLabel } from '../shared/labels'
import { Disclosure, ErrorBox, Intro, Spinner } from '../shared/ui'
import type { MappingSymbol, SchemaMapping } from '../types'

const KIND_LABELS: Record<string, string> = {
  equipment: 'Gerät',
  sensor: 'Sensor',
  actuator: 'Aktor',
  junction: 'Abzweig',
  terminal: 'Luftanschluss',
}

/** The library symbol of a mapping entry, drawn like in the schematic (40 × 40 px). */
export function SymbolPreview({ symbol, mapping }: { symbol: MappingSymbol; mapping: SchemaMapping }) {
  const size = 40
  const m = symbol.match
  if (m.stencil) {
    const style = mapping.libraryStyles?.[m.stencil]
    const arg = style ? stencilArgument(parseStyle(style).style.shape) : null
    const shape = arg ? decodeStencil(arg) : null
    if (!shape) return <span className="text-[10px] text-gray-400">{m.stencil}</span>
    const scale = Math.min((size - 4) / shape.w, (size - 4) / shape.h)
    const w = shape.w * scale
    const h = shape.h * scale
    const parts = renderStencil(shape, { x: (size - w) / 2, y: (size - h) / 2, width: w, height: h })
    return (
      <svg width={size} height={size} aria-label={symbol.name ?? symbol.id}>
        {parts.map((p, i) => (p.kind === 'path' ? <path key={i} d={p.d} fill={p.fill} stroke={p.stroke} strokeWidth={p.strokeWidth} /> : null))}
      </svg>
    )
  }
  if (m.shape === 'ellipse' && m.fill) {
    const r = Math.max(m.minSize ?? 6, 6) / 2
    return (
      <svg width={size} height={size} aria-label={symbol.name ?? symbol.id}>
        <circle cx={size / 2} cy={size / 2} r={r} fill={m.fill} />
      </svg>
    )
  }
  if (m.shape === 'ellipse' && !m.text) {
    return (
      <svg width={size} height={size} aria-label={symbol.name ?? symbol.id}>
        <circle cx={size / 2} cy={size / 2} r={2} fill="#000" />
      </svg>
    )
  }
  return (
    <svg width={size} height={size} aria-label={symbol.name ?? symbol.id}>
      {m.shape === 'rect' ? (
        <rect x={6} y={12} width={28} height={16} fill="#fff" stroke="#000" />
      ) : (
        <circle cx={size / 2} cy={size / 2} r={12} fill="#fff" stroke="#000" />
      )}
      <text x={size / 2} y={size / 2 + 3} fontSize={(m.text?.length ?? 0) > 2 ? 7 : 9} textAnchor="middle" fontFamily="Helvetica, Arial, sans-serif">
        {m.text}
      </text>
    </svg>
  )
}

/**
 * The mapping schematic → 223P the service applies (GET /api/mapping = ontology/schema-mapping.json):
 * which symbol becomes which 223P class, what the line colours and functional lines mean, how
 * labels are read. Read-only – the file is versioned in the repository.
 */
export function MappingView({ onBack }: { onBack?: () => void }) {
  const mapping = useQuery({ queryKey: ['mapping'], queryFn: () => backend.getMapping(), staleTime: Infinity })
  if (mapping.isLoading) return <Spinner label="Symbolzuordnung wird geladen…" />
  if (mapping.error || !mapping.data) return <ErrorBox error={mapping.error ?? 'Nicht gefunden'} prefix="Symbolzuordnung konnte nicht geladen werden" />
  const m = mapping.data

  return (
    <div className="mx-auto max-w-5xl space-y-6 p-4 text-sm">
      <div className="space-y-1">
        {onBack && (
          <button type="button" onClick={onBack} className="text-sm text-primary hover:underline">
            ← Alle Anlagen
          </button>
        )}
        <h2 className="text-base font-semibold text-gray-900">Symbolzuordnung: Schemasymbol → Anlagenelement</h2>
        <Intro>
          So liest die App ein Schema: welches Symbol welches Anlagenelement nach ASHRAE 223P wird, was die Linienfarben und gestrichelten Wirklinien
          bedeuten und wie Beschriftungen gelesen werden. Nur zum Nachschlagen – gepflegt wird die Zuordnung von der Administration.
        </Intro>
        <Disclosure summary="Technische Details">
          <p className="text-xs text-gray-500">
            Version {m.version}
            {m.ontology && <> · {m.ontology}</>} · Datei <code>ontology/schema-mapping.json</code>, Symbolbibliothek gaeco RLT <code>ontology/symbols/gaeco-rlt.drawio</code>
          </p>
        </Disclosure>
      </div>

      <section>
        <h3 className="mb-1 font-semibold text-gray-800">Symbole</h3>
        <div className="overflow-x-auto">
        <table className="w-full border border-gray-200 bg-white text-left">
          <thead className="bg-gray-50 text-xs uppercase text-gray-500">
            <tr>
              <th className="px-2 py-1.5">Symbol</th>
              <th className="px-2">Bezeichnung</th>
              <th className="px-2">Art</th>
              <th className="px-2">Wird zu</th>
              <th className="px-2">Hinweis</th>
            </tr>
          </thead>
          <tbody>
            {m.symbols.map((s) => (
              <tr key={s.id} className="border-t border-gray-100">
                <td className="px-2 py-1">
                  <SymbolPreview symbol={s} mapping={m} />
                </td>
                <td className="px-2">
                  <div className="font-medium">{s.name ?? s.id}</div>
                  <code className="text-[10px] text-gray-500">{s.id}</code>
                </td>
                <td className="px-2 text-xs">{KIND_LABELS[s.kind] ?? s.kind}</td>
                <td className="px-2 text-xs">
                  {s.classes.map(classLabel).join(' + ')}
                  <div className="font-mono text-[10px] text-gray-500">{s.classes.join(' + ')}</div>
                  {s.quantities && <div className="text-[10px] text-gray-500">{s.quantities.join(', ')}</div>}
                </td>
                <td className="px-2 text-xs">{s.status === 'assumption' && <span className="rounded bg-amber-100 px-1.5 py-0.5 text-amber-800">Annahme</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        </div>
      </section>

      {m.flowLines?.colors && (
        <section>
          <h3 className="mb-1 font-semibold text-gray-800">Luftwege (Linienfarbe → Luftart)</h3>
          <p className="mb-1 text-xs text-gray-500">
            Durchgezogene Linien ab Strichstärke {m.flowLines.minStrokeWidth ?? 2}: Verbindung in Flussrichtung ({m.flowLines.medium}); ein Sensor in der Linie beobachtet das Element davor.
          </p>
          <div className="flex flex-wrap gap-3">
            {Object.entries(m.flowLines.colors).map(([color, air]) => (
              <span key={color} className="flex items-center gap-1.5 text-xs">
                <svg width={32} height={8} aria-hidden="true">
                  <line x1={0} y1={4} x2={32} y2={4} stroke={color} strokeWidth={3} />
                </svg>
                {air} {m.terminals?.[air] && <span className="text-gray-500">({m.terminals[air]})</span>}
              </span>
            ))}
          </div>
        </section>
      )}

      {m.functionLines?.rules && (
        <section>
          <h3 className="mb-1 font-semibold text-gray-800">Wirklinien (gestrichelt)</h3>
          <ul className="list-inside list-disc text-xs text-gray-700">
            {m.functionLines.rules.map((r, i) => (
              <li key={i}>
                {r.from} → {r.to}: <code>{r.rel}</code>
              </li>
            ))}
          </ul>
        </section>
      )}

      {m.labels && (
        <section>
          <h3 className="mb-1 font-semibold text-gray-800">Beschriftungen</h3>
          <p className="text-xs text-gray-700">
            „Name – Rolle [ID · Signal]“: der Name benennt das Element, der Datenpunkt gehört dem Partner der Rolle.
          </p>
          {m.labels.roles && (
            <div className="mt-1 flex flex-wrap gap-1.5 text-xs">
              {Object.entries(m.labels.roles).map(([role, target]) => (
                <span key={role} className="rounded bg-gray-100 px-1.5 py-0.5">
                  {role} → {target}
                </span>
              ))}
            </div>
          )}
          {m.labels.virtual && <p className="mt-1 text-xs text-gray-600">Berechnete Werte (ohne Sensor): {m.labels.virtual.join(', ')}</p>}
        </section>
      )}
    </div>
  )
}
