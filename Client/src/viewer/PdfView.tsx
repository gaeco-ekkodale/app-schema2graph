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
import type { PDFDocumentProxy, PDFPageProxy } from 'pdfjs-dist'
import { openPdf } from '../pdf/pdfjs'
import { boxToView, PageSize, unionBoxes } from '../pdf/boxes'
import type { Rect } from '../drawio/parse'
import type { PdfBox } from '../types'
import { ErrorBox, Spinner } from '../shared/ui'
import { PanZoomStage } from './PanZoomStage'
import { MARK_COLORS, type Mark } from './marks'
import type { SchematicElement } from './SchematicViewer'

// Resolution of the page bitmap relative to PDF points. The page is drawn once and scaled with
// CSS; 2.5 keeps an A3 schematic readable up to about 250 % zoom.
const RENDER_SCALE = 2.5

interface PageInfo {
  page: PDFPageProxy
  size: PageSize
  rotation: number
  /** Size of the rendered page at scale 1 (rotation applied), in CSS px = world units. */
  width: number
  height: number
}

export function PdfView({
  data,
  elements,
  selectedKey,
  focusToken,
  marks,
  onSelect,
}: {
  data: ArrayBuffer
  elements: SchematicElement[]
  selectedKey?: string | null
  focusToken?: string | number | null
  marks?: Record<string, Mark>
  onSelect?: (key: string | null) => void
}) {
  const [doc, setDoc] = useState<PDFDocumentProxy | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [pageNumber, setPageNumber] = useState(1)
  const [info, setInfo] = useState<PageInfo | null>(null)
  const canvasRef = useRef<HTMLCanvasElement>(null)

  // Other bytes: drop the open document and its error (during render, not in an effect).
  const [docFor, setDocFor] = useState(data)
  if (docFor !== data) {
    setDocFor(data)
    setDoc(null)
    setError(null)
  }

  useEffect(() => {
    let cancelled = false
    let opened: PDFDocumentProxy | null = null
    openPdf(data)
      .then((d) => {
        opened = d
        if (cancelled) void d.loadingTask.destroy()
        else setDoc(d)
      })
      .catch((e) => !cancelled && setError(e))
    return () => {
      cancelled = true
      void opened?.loadingTask.destroy()
    }
  }, [data])

  // The page of the selected element
  const selected = elements.find((e) => e.key === selectedKey)
  const selectedBox: PdfBox | null = selected?.pdf ?? unionBoxes((selected?.pdfDataPoints ?? []).map((d) => d.box))
  if (selectedBox && doc && selectedBox.page !== pageNumber && selectedBox.page <= doc.numPages) setPageNumber(selectedBox.page)

  useEffect(() => {
    if (!doc) return
    let cancelled = false
    doc
      .getPage(Math.min(pageNumber, doc.numPages))
      .then((page) => {
        if (cancelled) return
        const [x0, y0, x1, y1] = page.view
        const vp = page.getViewport({ scale: 1 })
        setInfo({ page, size: { width: x1 - x0, height: y1 - y0 }, rotation: page.rotate, width: vp.width, height: vp.height })
      })
      .catch((e) => !cancelled && setError(e))
    return () => {
      cancelled = true
    }
  }, [doc, pageNumber])

  useEffect(() => {
    const canvas = canvasRef.current
    if (!info || !canvas) return
    const viewport = info.page.getViewport({ scale: RENDER_SCALE })
    canvas.width = Math.floor(viewport.width)
    canvas.height = Math.floor(viewport.height)
    const task = info.page.render({ canvas, viewport })
    task.promise.catch((e: unknown) => {
      if ((e as { name?: string })?.name !== 'RenderingCancelledException') setError(e)
    })
    return () => task.cancel()
  }, [info])

  const world = useMemo<Rect>(() => ({ x: 0, y: 0, width: info?.width ?? 1, height: info?.height ?? 1 }), [info])

  const onPage = (b: PdfBox | null | undefined): b is PdfBox => !!b && b.page === pageNumber
  const view = (b: PdfBox) => (info ? boxToView(b, info.size, info.rotation, 1) : { left: 0, top: 0, width: 0, height: 0 })
  const focus: Rect | null = info && onPage(selectedBox) ? (({ left, top, width, height }) => ({ x: left, y: top, width, height }))(view(selectedBox)) : null

  if (error) return <ErrorBox error={error} prefix="PDF konnte nicht angezeigt werden" />
  if (!doc || !info) return <Spinner label="PDF wird geladen…" />

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      {doc.numPages > 1 && (
        <div className="flex items-center gap-2 border-b border-gray-100 px-3 py-1 text-xs text-gray-600">
          <button type="button" disabled={pageNumber <= 1} onClick={() => setPageNumber(pageNumber - 1)} className="rounded px-1.5 hover:bg-gray-100 disabled:opacity-40">‹</button>
          Seite {pageNumber} / {doc.numPages}
          <button type="button" disabled={pageNumber >= doc.numPages} onClick={() => setPageNumber(pageNumber + 1)} className="rounded px-1.5 hover:bg-gray-100 disabled:opacity-40">›</button>
        </div>
      )}
      <PanZoomStage world={world} focus={focus} focusToken={focusToken} onBackgroundClick={() => onSelect?.(null)} label="Schema-PDF">
        <div style={{ position: 'absolute', left: 0, top: 0, width: info.width, height: info.height }} className="bg-white shadow">
          <canvas ref={canvasRef} data-background="1" style={{ width: info.width, height: info.height, display: 'block' }} />
          {elements.map((el) => {
            const mark = marks?.[el.key]
            const isSelected = el.key === selectedKey
            const borderColor = isSelected ? '#2563eb' : mark ? MARK_COLORS[mark] : 'rgba(37, 99, 235, 0.35)'
            return (
              <div key={el.key}>
                {onPage(el.pdf) && (
                  <button
                    type="button"
                    title={el.name}
                    aria-label={el.name}
                    data-key={el.key}
                    onClick={(e) => {
                      e.stopPropagation()
                      onSelect?.(el.key)
                    }}
                    className="absolute rounded-sm"
                    style={{
                      ...rectStyle(view(el.pdf)),
                      border: `${isSelected ? 2 : 1}px solid ${borderColor}`,
                      background: isSelected ? 'rgba(37, 99, 235, 0.15)' : mark ? `${MARK_COLORS[mark]}14` : 'transparent',
                    }}
                  />
                )}
                {el.pdfDataPoints.filter((d) => onPage(d.box)).map((d) => (
                  <button
                    type="button"
                    key={d.id}
                    title={`${d.id} · ${el.name}`}
                    aria-label={`Datenpunkt ${d.id}`}
                    onClick={(e) => {
                      e.stopPropagation()
                      onSelect?.(el.key)
                    }}
                    className="absolute"
                    style={{
                      ...rectStyle(view(d.box)),
                      border: `1px dashed ${isSelected ? '#2563eb' : 'rgba(217, 119, 6, 0.6)'}`,
                      background: isSelected ? 'rgba(37, 99, 235, 0.15)' : 'transparent',
                    }}
                  />
                ))}
              </div>
            )
          })}
        </div>
      </PanZoomStage>
    </div>
  )
}

const rectStyle = (r: { left: number; top: number; width: number; height: number }) => ({
  left: r.left,
  top: r.top,
  width: Math.max(r.width, 2),
  height: Math.max(r.height, 2),
})
