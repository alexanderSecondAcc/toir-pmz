import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { query } from '../api'
import { useCan } from '../auth'
import * as L from '../labels'
import { useData } from '../live'
import { NewRequest } from '../NewRequest'
import { RequestCard } from '../RequestCard'
import { Badge, Pager, Table } from '../ui'
import type { Brigade, Paged, Request, Workshop } from '../types'

const SIZE = 20

export function RequestsPage() {
  const can = useCan()
  // фильтры хранятся в адресе: ссылкой можно поделиться, у каждой вкладки свои
  const [params, setParams] = useSearchParams()
  const get = (k: string) => params.get(k) ?? ''
  const set = (changes: Record<string, string>, keepPage = false) => setParams(p => {
    for (const [k, v] of Object.entries(changes)) v ? p.set(k, v) : p.delete(k)
    if (!keepPage) p.delete('page')
    return p
  }, { replace: true })

  const [search, setSearch] = useState(get('search'))
  useEffect(() => {
    if (search === get('search')) return
    const t = setTimeout(() => set({ search }), 300)
    return () => clearTimeout(t)
  }, [search])

  const page = Number(get('page')) || 1
  const sort = get('sort') || 'created'
  const desc = get('desc') !== 'false'
  const filters = Object.fromEntries(['search', 'status', 'type', 'priority', 'workshopId', 'brigadeId', 'from', 'to', 'openOnly'].map(k => [k, get(k)]))
  const { data, error, reload } = useData<Paged<Request>>(`requests?${query({ ...filters, sort, desc, page, size: SIZE })}`)
  const { data: workshops } = useData<Workshop[]>('workshops')
  const { data: brigades } = useData<Brigade[]>('brigades')
  const allWorkshops = !['master', 'foreman', 'worker'].includes(can.role)

  const select = (name: string, title: string, options: [string | number, string][]) => (
    <select aria-label={title} value={get(name)} onChange={e => set({ [name]: e.target.value })}>
      <option value="">{title}: все</option>{options.map(([k, t]) => <option key={k} value={k}>{t}</option>)}
    </select>
  )
  return (
    <section>
      <div className="head"><h1>Заявки</h1>{can.create && <button className="primary" onClick={() => set({ new: '1' }, true)}>Новая заявка</button>}</div>
      <div className="filters">
        <input type="search" placeholder="Номер, оборудование, описание" value={search} onChange={e => setSearch(e.target.value)} />
        {select('status', 'Статус', Object.entries(L.requestStatus))}
        {select('type', 'Тип', Object.entries(L.requestType))}
        {select('priority', 'Приоритет', Object.entries(L.priority))}
        {allWorkshops && select('workshopId', 'Цех', (workshops ?? []).map(w => [w.id, w.shortName]))}
        {allWorkshops && select('brigadeId', 'Бригада', (brigades ?? []).map(b => [b.id, `№${b.number}`]))}
        <label className="inline">с <input type="date" value={get('from')} onChange={e => set({ from: e.target.value })} /></label>
        <label className="inline">по <input type="date" value={get('to')} onChange={e => set({ to: e.target.value })} /></label>
        <label className="check"><input type="checkbox" checked={get('openOnly') === 'true'} onChange={e => set({ openOnly: e.target.checked ? 'true' : '' })} />Только открытые</label>
        {Object.values(filters).some(Boolean) && <button className="link" onClick={() => { setSearch(''); setParams({}) }}>Сбросить</button>}
      </div>
      {error ? <p className="error">{error}</p> : (
        <Table rows={data?.items} rowKey={r => r.id} onRow={r => set({ id: String(r.id) }, true)} sort={sort} desc={desc}
          onSort={k => set({ sort: k, desc: String(k === sort ? !desc : true) })}
          columns={[
            { title: 'Номер', sort: 'created', render: r => r.number },
            { title: 'Создана', render: r => L.dateTime(r.createdAt) },
            { title: 'Оборудование', sort: 'equipment', render: r => <><b>{r.inventoryNumber}</b> {r.equipment}</> },
            { title: 'Описание', render: r => <span className="clip">{r.description}</span> },
            { title: 'Тип', render: r => <Badge code={r.type} labels={L.requestType} /> },
            { title: 'Приоритет', sort: 'priority', render: r => L.priority[r.priority] },
            { title: 'Бригада', render: r => (r.brigadeNumber ? `№${r.brigadeNumber}` : '–') },
            { title: 'Статус', sort: 'status', render: r => <Badge code={r.status} labels={L.requestStatus} /> }
          ]} />
      )}
      {data && <Pager page={page} size={SIZE} total={data.total} onPage={p => set({ page: String(p) }, true)} />}
      {get('new') && can.create && <NewRequest onClose={() => set({ new: '' }, true)} onCreated={id => { set({ new: '', id: String(id) }, true); void reload() }} />}
      {get('id') && !get('new') && <RequestCard key={get('id')} id={Number(get('id'))} onClose={() => { set({ id: '' }, true); void reload() }} />}
    </section>
  )
}
