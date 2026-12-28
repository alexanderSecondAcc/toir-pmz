import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import type { ChartItem } from './types'

// ----- всплывающие сообщения -----
type Toast = { id: number; text: string; kind: 'ok' | 'error' | 'info' }
let push: (t: Omit<Toast, 'id'>) => void = () => {}
export const toast = (text: string, kind: Toast['kind'] = 'ok') => push({ text, kind })

export function Toasts() {
  const [items, setItems] = useState<Toast[]>([])
  useEffect(() => {
    let next = 0
    push = t => {
      const id = next++
      setItems(x => [...x.slice(-3), { ...t, id }])
      setTimeout(() => setItems(x => x.filter(i => i.id !== id)), t.kind === 'error' ? 7000 : 4000)
    }
  }, [])
  return <div className="toasts" role="status">{items.map(t => <div key={t.id} className={`toast ${t.kind}`}>{t.text}</div>)}</div>
}

/** Выполняет действие и показывает результат. Возвращает true при успехе. */
export async function act(fn: () => Promise<unknown>, success?: string) {
  try {
    await fn()
    if (success) toast(success)
    return true
  } catch (e) {
    toast((e as Error).message, 'error')
    return false
  }
}

// ----- модальное окно -----
export function Modal({ title, wide, onClose, children }: { title: string; wide?: boolean; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => { ref.current?.showModal() }, [])
  return (
    <dialog ref={ref} className={wide ? 'wide' : ''} onClose={onClose} onMouseDown={e => e.target === ref.current && ref.current?.close()}>
      <div className="dialog-body">
        <header><h2>{title}</h2><button type="button" className="ghost" aria-label="Закрыть" onClick={() => ref.current?.close()}>✕</button></header>
        {children}
      </div>
    </dialog>
  )
}

// ----- форма по описанию полей -----
export interface FieldDef {
  name: string
  label: string
  type?: 'text' | 'number' | 'date' | 'email' | 'password' | 'textarea' | 'select' | 'checkbox'
  options?: [string | number, string][]
  required?: boolean
  numeric?: boolean      // значение select отправляется числом
  hint?: string
  min?: number
}
export type Values = Record<string, unknown>

export function Form({ fields, initial, submit, onSubmit }: {
  fields: FieldDef[]; initial: Values; submit: string; onSubmit: (v: Values) => Promise<unknown>
}) {
  const [values, setValues] = useState<Values>(initial)
  const [busy, setBusy] = useState(false)
  const set = (name: string, v: unknown) => setValues(x => ({ ...x, [name]: v }))

  async function send(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    const result: Values = { ...values }
    for (const f of fields) {
      const v = result[f.name]
      if (f.type === 'checkbox') result[f.name] = !!v
      else if (v === '' || v === undefined) result[f.name] = null
      else if (f.type === 'number' || f.numeric) result[f.name] = Number(v)
    }
    await onSubmit(result)
    setBusy(false)
  }

  return (
    <form onSubmit={send}>
      {fields.map((f, i) => {
        const v = values[f.name]
        const common = { required: f.required, autoFocus: i === 0 }
        if (f.type === 'checkbox')
          return <label key={f.name} className="check"><input type="checkbox" checked={!!v} onChange={e => set(f.name, e.target.checked)} />{f.label}</label>
        return (
          <label key={f.name}>
            <span>{f.label}{f.required && ' *'}</span>
            {f.type === 'select'
              ? <select {...common} value={String(v ?? '')} onChange={e => set(f.name, e.target.value)}>
                  <option value="">Не выбрано</option>
                  {f.options!.map(([k, t]) => <option key={k} value={k}>{t}</option>)}
                </select>
              : f.type === 'textarea'
                ? <textarea {...common} rows={3} value={String(v ?? '')} onChange={e => set(f.name, e.target.value)} />
                : <input {...common} type={f.type ?? 'text'} step="any" min={f.min} value={String(v ?? '')}
                    autoComplete={f.type === 'password' ? 'new-password' : undefined} onChange={e => set(f.name, e.target.value)} />}
            {f.hint && <small>{f.hint}</small>}
          </label>
        )
      })}
      <footer><button className="primary" disabled={busy}>{submit}</button></footer>
    </form>
  )
}

// ----- таблица: на телефоне строки превращаются в карточки -----
export interface Column<T> { title: string; render: (row: T) => ReactNode; sort?: string; right?: boolean }

export function Table<T>({ columns, rows, rowKey, onRow, sort, desc, onSort, empty = 'Ничего не найдено' }: {
  columns: Column<T>[]; rows: T[] | undefined; rowKey: (r: T) => string | number; onRow?: (r: T) => void
  sort?: string; desc?: boolean; onSort?: (key: string) => void; empty?: string
}) {
  if (!rows) return <p className="muted">Загрузка…</p>
  if (!rows.length) return <p className="empty">{empty}</p>
  return (
    <table>
      <thead>
        <tr>{columns.map((c, i) => (
          <th key={i} className={c.right ? 'right' : ''} aria-sort={c.sort && c.sort === sort ? (desc ? 'descending' : 'ascending') : undefined}>
            {c.sort && onSort
              ? <button type="button" className="sort" onClick={() => onSort(c.sort!)}>{c.title}{c.sort === sort && (desc ? ' ↓' : ' ↑')}</button>
              : c.title}
          </th>))}
        </tr>
      </thead>
      <tbody>
        {rows.map(r => (
          <tr key={rowKey(r)} className={onRow ? 'click' : ''} tabIndex={onRow ? 0 : undefined}
            onClick={() => onRow?.(r)} onKeyDown={e => e.key === 'Enter' && e.target === e.currentTarget && onRow?.(r)}>
            {columns.map((c, i) => <td key={i} data-label={c.title} className={c.right ? 'right' : ''}><div>{c.render(r)}</div></td>)}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

export function Pager({ page, size, total, onPage }: { page: number; size: number; total: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / size))
  return (
    <div className="pager">
      <span className="muted">Всего: {total}</span>
      {pages > 1 && <>
        <button disabled={page <= 1} onClick={() => onPage(page - 1)}>Назад</button>
        <span>{page} из {pages}</span>
        <button disabled={page >= pages} onClick={() => onPage(page + 1)}>Вперёд</button>
      </>}
    </div>
  )
}

export const Badge = ({ code, labels }: { code: string; labels: Record<string, string> }) =>
  <span className={`badge ${code}`}>{labels[code] ?? code}</span>

/** Горизонтальная столбчатая диаграмма с подписанными значениями. */
export function Bars({ items, unit = '', labels }: { items: ChartItem[]; unit?: string; labels?: Record<string, string> }) {
  const max = Math.max(...items.map(i => i.value), 0.01)
  if (!items.some(i => i.value > 0)) return <p className="empty">Нет данных за период</p>
  return (
    <ul className="bars">
      {items.map(i => (
        <li key={i.label}>
          <span>{labels?.[i.label] ?? i.label}</span>
          <div><i style={{ width: `${(i.value / max) * 78}%` }} /><b>{i.value.toLocaleString('ru-RU')} {unit}</b></div>
        </li>
      ))}
    </ul>
  )
}
