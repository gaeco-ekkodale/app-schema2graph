// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { PDFDocumentProxy } from 'pdfjs-dist'
import workerAsset from 'pdfjs-dist/build/pdf.worker.min.mjs?url'

// pdf.js is loaded on demand (it is large) and its worker is bundled with the app – no CDN.
//
// Inside the PluginHost this module runs on the host's origin while its files are served by the
// schema2graph client: a Worker cannot be created from a cross-origin URL. The worker script is
// therefore fetched (nginx sends CORS headers) and started from a same-origin blob URL. If that
// fails, pdf.js falls back to its in-thread "fake worker" via workerSrc.

let ready: Promise<typeof import('pdfjs-dist')> | null = null

/**
 * The worker URL relative to this chunk, so it points at the client even when the host loads the
 * remote through a proxy path: in the build, chunk and worker both sit in assets/. In development
 * Vite serves the worker from an absolute path of the dev server.
 *
 * The path goes into `new URL` as a variable on purpose: Vite rewrites `new URL(<template literal>,
 * import.meta.url)` into a glob over this source folder, which resolved to `assets/undefined`.
 */
const workerUrl = () => {
  const path = import.meta.env.PROD ? `./${workerAsset.split('/').pop()}` : workerAsset
  return new URL(path, import.meta.url).href
}

async function load(): Promise<typeof import('pdfjs-dist')> {
  const pdfjs = await import('pdfjs-dist')
  const url = workerUrl()
  pdfjs.GlobalWorkerOptions.workerSrc = url
  try {
    const res = await fetch(url)
    if (!res.ok) throw new Error(`HTTP ${res.status}`)
    // A wrong path gets the SPA's index.html with 200: as a worker it dies without a word and
    // pdf.js would wait for it forever.
    const type = res.headers.get('content-type') ?? ''
    if (!/javascript|ecmascript/i.test(type)) throw new Error(`not a script (${type || 'no content type'})`)
    const blob = new Blob([await res.text()], { type: 'text/javascript' })
    pdfjs.GlobalWorkerOptions.workerPort = new Worker(URL.createObjectURL(blob), { type: 'module' })
  } catch (e) {
    console.warn('[Schema2Graph] pdf.js worker from blob failed, using workerSrc', e)
  }
  return pdfjs
}

export function pdfjsLib() {
  ready ??= load()
  return ready
}

/** Opens a PDF from its bytes. pdf.js takes ownership of the buffer: a copy is passed. */
export async function openPdf(data: ArrayBuffer): Promise<PDFDocumentProxy> {
  const pdfjs = await pdfjsLib()
  return pdfjs.getDocument({ data: new Uint8Array(data.slice(0)) }).promise
}
