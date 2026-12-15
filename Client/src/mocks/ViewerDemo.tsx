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
import { useSearchParams } from 'react-router-dom'
import { backend } from '../api/schema2graph'
import Schema2GraphViewer from '../Schema2GraphViewer'
import { PluginShell } from '../shared/PluginShell'
import { Spinner } from '../shared/ui'

/**
 * Plays the PluginHost with its viewer bar (local development only): a node list on the left, the
 * viewer on the right, the selection in `?nodeId=`, changed by the list and by the viewer's `select`.
 */
export default function ViewerDemo() {
  return (
    <PluginShell>
      <DemoTable />
    </PluginShell>
  )
}

function DemoTable() {
  const [params, setParams] = useSearchParams()
  const nodeId = params.get('nodeId')
  const nodes = useQuery({
    queryKey: ['demo-nodes'],
    queryFn: async () => {
      const plants = await backend.listPlants()
      const lists = await Promise.all(plants.map((p) => backend.getViewerElements(p.id)))
      return lists.flat().filter((e) => e.nodeId)
    },
  })

  return (
    <div className="flex min-h-0 flex-1">
      <aside className="w-80 shrink-0 overflow-y-auto border-r border-gray-200 bg-white text-sm">
        <div className="sticky top-0 border-b border-gray-200 bg-gray-50 px-3 py-2 text-xs font-semibold uppercase text-gray-500">Knoten (wie InstanceService-Tabelle)</div>
        {nodes.isLoading && <Spinner />}
        {nodes.data?.map((e) => (
          <button
            key={e.nodeId}
            type="button"
            onClick={() => setParams({ nodeId: e.nodeId! })}
            className={`block w-full border-b border-gray-100 px-3 py-1.5 text-left ${e.nodeId === nodeId ? 'bg-primary/10' : 'hover:bg-gray-50'}`}
          >
            <div className="font-medium">{e.name}</div>
            <div className="text-[11px] text-gray-500">{e.classes.join(', ')}</div>
          </button>
        ))}
      </aside>
      <section className="flex min-w-0 flex-1 flex-col">
        <Schema2GraphViewer selection={nodeId ? { nodeId } : null} select={(s) => setParams(s ? { nodeId: s.nodeId } : {})} />
      </section>
    </div>
  )
}
