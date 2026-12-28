import { useState, type ReactNode } from 'react'
import { api } from './api'
import { useData } from './live'
import { act, Form, Modal, Table, type Column, type FieldDef, type Values } from './ui'

/** Таблица с добавлением, правкой и удалением для простой сущности. */
export function CrudPage<T extends object>({ title, path, query = '', columns, fields, keyName = 'id' as keyof T, empty, canEdit, canDelete, canAdd = canEdit, name, toolbar, prepare }: {
  title: string; path: string; query?: string; columns: Column<T>[]; fields: (item: T | null) => FieldDef[]; keyName?: keyof T
  empty: Values; canEdit: boolean; canDelete: boolean; canAdd?: boolean; name: (item: T) => string; toolbar?: ReactNode
  prepare?: (v: Values) => Values
}) {
  const { data, error, reload } = useData<T[] | { items: T[] }>(path + query)
  const [editing, setEditing] = useState<T | 'new' | null>(null)
  const rows = Array.isArray(data) ? data : data?.items
  const item = editing === 'new' ? null : editing

  async function save(v: Values) {
    const body = prepare ? prepare(v) : v
    const ok = await act(() => item ? api.put(`${path}/${String(item[keyName])}`, body) : api.post(path, body), 'Сохранено')
    if (ok) { setEditing(null); void reload() }
  }

  async function remove() {
    if (!item || !confirm(`Удалить «${name(item)}»?`)) return
    if (await act(() => api.delete(`${path}/${String(item[keyName])}`), 'Удалено')) { setEditing(null); void reload() }
  }

  return (
    <section>
      <div className="head"><h1>{title}</h1>{canAdd && <button className="primary" onClick={() => setEditing('new')}>Добавить</button>}</div>
      {toolbar}
      {error ? <p className="error">{error}</p> : <Table columns={columns} rows={rows} rowKey={r => String(r[keyName])} onRow={canEdit ? setEditing : undefined} />}
      {editing && (
        <Modal title={item ? name(item) : 'Новая запись'} onClose={() => setEditing(null)}>
          <Form fields={fields(item)} initial={item ? { ...item } as Values : empty} submit="Сохранить" onSubmit={save} />
          {item && canDelete && <button className="link danger" onClick={() => void remove()}>Удалить</button>}
        </Modal>
      )}
    </section>
  )
}
