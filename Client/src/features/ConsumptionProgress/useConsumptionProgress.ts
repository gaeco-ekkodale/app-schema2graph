// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useRef } from 'react'

const PROGRESS_CHANGED_EVENT = 'ProgressChanged'

export type ConsumptionProgress = {
  /** The stream: `graph` (the use case's graph, read) or `plants` (the snapshot batch of a plant, sent). */
  source: string
  /** Events not applied or not sent yet; 0 when caught up. */
  pending: number
  /** For `plants` the events of the batch the broker acknowledged; for `graph` the read position, which moves whenever it applied something. */
  applied: number
  /** For `plants` the source of the batch (`plant-<plantKey>`); null for `graph`. */
  subjectId: string | null
  /** For `plants` true while the broker cannot be reached. */
  retrying: boolean
  /** For `graph` true while the projection rebuilds from its topic. */
  rereading: boolean
}

/**
 * Connects to the progress hub of the Schema2Graph server (`/hubs/progress`) and calls `onProgress` with
 * every `ProgressChanged`, the first one right after connecting.
 */
export const useConsumptionProgress = (hubUrl: string, onProgress: (progress: ConsumptionProgress[]) => void) => {
  const onProgressRef = useRef(onProgress)

  useEffect(() => {
    onProgressRef.current = onProgress
  })

  useEffect(() => {
    let abandoned = false

    // Web sockets only and without credentials: the hub answers any origin with a wildcard, which a
    // browser rejects with credentials. It carries counts only.
    const connection = new HubConnectionBuilder()
      .withUrl(hubUrl, { withCredentials: false, transport: HttpTransportType.WebSockets })
      .configureLogging(LogLevel.Warning)
      .withAutomaticReconnect()
      .build()

    connection.on(PROGRESS_CHANGED_EVENT, (progress: ConsumptionProgress[]) => onProgressRef.current(progress))

    connection.start().catch((error) => {
      // Stopping a connection that is still starting rejects the start.
      if (!abandoned) console.error('Progress of Schema2Graph unavailable:', error)
    })

    return () => {
      abandoned = true
      connection.stop().catch((error) => console.error('Failed to close the progress connection:', error))
    }
  }, [hubUrl])
}
