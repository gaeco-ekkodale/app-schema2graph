// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useEffect, useRef, useState } from 'react'
import { errorText } from './labels'

/** Small badge with the number of BACtwin data points linked to a building object. */
export function DataPointBadge({ count, title }: { count: number; title?: string }) {
  return (
    <span
      title={title ?? `${count} BACtwin-Datenpunkt(e)`}
      className="ml-auto shrink-0 rounded bg-secondary/40 px-1.5 py-0.5 text-[10px] font-semibold tracking-wide text-primary"
    >
      DP {count}
    </span>
  )
}

export function Hint({ children }: { children: ReactNode }) {
  return <div className="p-4 text-sm text-gray-500">{children}</div>
}

/** One lead sentence under the title of a view: what it is and what it is for. */
export function Intro({ children }: { children: ReactNode }) {
  return <p className="max-w-3xl text-sm text-gray-600">{children}</p>
}

/** The error in plain words; what the service or the browser said exactly sits behind "Technische Details". */
export function ErrorBox({ error, prefix }: { error: unknown; prefix?: string }) {
  const { text, detail } = errorText(error)
  return (
    <div className="m-3 rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-800" role="alert">
      {prefix ? `${prefix}: ` : ''}
      {text}
      {detail && (
        <div className="mt-1 text-xs">
          <Disclosure summary="Technische Details">
            <code className="[overflow-wrap:anywhere]">{detail}</code>
          </Disclosure>
        </div>
      )}
    </div>
  )
}

export function Spinner({ label = 'Lädt…' }: { label?: string }) {
  return (
    <div className="flex items-center gap-2 p-4 text-sm text-gray-500" role="status">
      <span className="h-4 w-4 animate-spin rounded-full border-2 border-gray-300 border-t-primary" />
      {label}
    </div>
  )
}

export function Section({ title, children, actions }: { title: string; children: ReactNode; actions?: ReactNode }) {
  return (
    <section className="rounded-lg border border-gray-200 bg-white shadow-sm">
      <header className="flex flex-wrap items-center gap-2 border-b border-gray-100 px-4 py-2.5">
        <h2 className="text-sm font-semibold text-gray-800">{title}</h2>
        <div className="ml-auto flex flex-wrap items-center gap-2">{actions}</div>
      </header>
      <div className="p-4">{children}</div>
    </section>
  )
}

/** Label/value rows; on narrow screens the label sits above its value. */
export function Fields({ rows }: { rows: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-1 gap-x-4 gap-y-1.5 text-sm sm:grid-cols-[minmax(8rem,max-content)_minmax(0,1fr)]">
      {rows.map(([label, value]) => (
        <div key={label} className="contents">
          <dt className="text-gray-500">{label}</dt>
          <dd className="mb-1 text-gray-900 [overflow-wrap:anywhere] sm:mb-0">{value ?? '—'}</dd>
        </div>
      ))}
    </dl>
  )
}

export type Tone = 'neutral' | 'ok' | 'warn' | 'error'

const TONES: Record<Tone, string> = {
  neutral: 'border-gray-200 bg-white text-gray-900',
  ok: 'border-green-200 bg-green-50 text-green-900',
  warn: 'border-amber-200 bg-amber-50 text-amber-900',
  error: 'border-red-200 bg-red-50 text-red-900',
}

/** One key fact as a small card: big value, label below. */
export function Fact({ value, label, tone = 'neutral', title }: { value: ReactNode; label: string; tone?: Tone; title?: string }) {
  return (
    <div className={`min-w-[7.5rem] flex-1 rounded-md border px-3 py-1.5 ${TONES[tone]}`} title={title}>
      <div className="text-lg font-semibold leading-tight">{value}</div>
      <div className="text-xs opacity-80">{label}</div>
    </div>
  )
}

/** A result in one sentence, coloured by its outcome; optional actions on the right. */
export function Banner({ tone, title, children, actions }: { tone: Tone; title: ReactNode; children?: ReactNode; actions?: ReactNode }) {
  return (
    <div className={`flex flex-wrap items-center gap-3 rounded-lg border px-4 py-3 ${TONES[tone]}`} role={tone === 'error' ? 'alert' : 'status'}>
      <div className="min-w-0 flex-1">
        <div className="font-semibold">{title}</div>
        {children && <div className="mt-0.5 text-sm opacity-90">{children}</div>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </div>
  )
}

/** Collapsed extra content ("Technische Details"), closed by default. */
export function Disclosure({ summary, children, defaultOpen = false }: { summary: ReactNode; children: ReactNode; defaultOpen?: boolean }) {
  return (
    <details className="group text-sm" open={defaultOpen || undefined}>
      <summary className="flex cursor-pointer list-none items-center gap-1 text-gray-500 hover:text-gray-800">
        <span className="inline-block w-3 transition-transform group-open:rotate-90" aria-hidden="true">
          ▸
        </span>
        {summary}
      </summary>
      <div className="mt-2 pl-4">{children}</div>
    </details>
  )
}

export type MenuItem = { label: string; onSelect: () => void; danger?: boolean; disabled?: boolean }

/**
 * "⋯" button with a small list of further actions; closes on choice, outside click and Escape, and
 * Escape gives the focus back to the button.
 */
export function Menu({ label, items }: { label: string; items: MenuItem[] }) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (!open) return
    root.current?.querySelector<HTMLElement>('[data-menu-item]')?.focus()
    const close = (e: MouseEvent | KeyboardEvent) => {
      if (e instanceof KeyboardEvent) {
        if (e.key !== 'Escape') return
        setOpen(false)
        trigger.current?.focus()
      } else if (!root.current?.contains(e.target as Node)) {
        setOpen(false)
      }
    }
    document.addEventListener('mousedown', close)
    document.addEventListener('keydown', close)
    return () => {
      document.removeEventListener('mousedown', close)
      document.removeEventListener('keydown', close)
    }
  }, [open])

  return (
    <div ref={root} className="relative">
      <button
        ref={trigger}
        type="button"
        aria-label={label}
        title={label}
        aria-haspopup="true"
        aria-expanded={open}
        onClick={() => setOpen((o) => !o)}
        className="rounded-md px-2 py-0.5 text-lg leading-none text-gray-500 hover:bg-gray-100 hover:text-gray-800"
      >
        ⋯
      </button>
      {open && (
        <div className="absolute right-0 z-30 mt-1 min-w-56 rounded-md border border-gray-200 bg-white py-1 shadow-lg">
          {items.map((item) => (
            <button
              key={item.label}
              data-menu-item
              type="button"
              disabled={item.disabled}
              onClick={() => {
                setOpen(false)
                item.onSelect()
              }}
              className={`block w-full px-3 py-1.5 text-left text-sm disabled:text-gray-400 ${item.danger ? 'text-red-700 hover:bg-red-50' : 'text-gray-800 hover:bg-gray-100'}`}
            >
              {item.label}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
