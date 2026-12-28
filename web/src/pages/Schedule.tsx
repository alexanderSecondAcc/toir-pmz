import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, query } from '../api'
import { useCan } from '../auth'
import * as L from '../labels'
import { useData } from '../live'
import { act, Badge, Form, Modal, Table } from '../ui'
import type { Brigade, Equipment, MaintenanceType, Paged, Request, ScheduleItem } from '../types'

export function SchedulePage() {
  const can = useCan()
  const navigate = useNavigate()
  const thisYear = new Date().getFullYear()
  const [year, setYear] = useState(0)   // 0: все ещё не выполненные
  const [editing, setEditing] = useState<ScheduleItem | 'new' | null>(null)
  const { data, error, reload } = useData<ScheduleItem[]>(`schedule?${query(year ? { from: `${year}-01-01`, to: `${year}-12-31` } : {})}`)
  const { data: equipment } = useData<Paged<Equipment>>('equipment?size=500')
  const { data: brigades } = useData<Brigade[]>('brigades')
  const { data: types } = useData<MaintenanceType[]>('maintenance-types')
  const rows = year ? data : data?.filter(s => s.status !== 'done')
  const item = editing === 'new' ? null : editing
  const soon = L.isoDate(new Date(Date.now() + 3 * 86400000))
  const today = L.isoDate(new Date())

  const createRequest = (s: ScheduleItem) => act(async () => {
    const r = await api.post<Request>(`schedule/${s.id}/request`)
    navigate(`/requests?id=${r.id}`)
  }, 'Заявка создана')

  return (
    <section>
      <div className="head"><h1>График ТО</h1>{can.plan && <button className="primary" onClick={() => setEditing('new')}>Добавить</button>}</div>
      <div className="filters">
        <select aria-label="Период" value={year} onChange={e => setYear(Number(e.target.value))}>
          <option value={0}>Все предстоящие</option>
          {[thisYear - 1, thisYear, thisYear + 1, thisYear + 2].map(y => <option key={y} value={y}>{y} год</option>)}
        </select>
      </div>
      {error ? <p className="error">{error}</p> : (
        <Table rows={rows} rowKey={s => s.id} onRow={can.plan ? s => s.status === 'planned' && setEditing(s) : undefined} empty="Плановых ТО за период нет" columns={[
          { title: 'Дата', render: s => <>{L.date(s.plannedDate)}{s.status === 'planned' && s.plannedDate <= soon && <span className="badge high">{s.plannedDate < today ? 'просрочено' : 'скоро'}</span>}</> },
          { title: 'Вид ТО', render: s => `${s.typeCode} ${types?.find(t => t.code === s.typeCode)?.name ?? ''}` },
          { title: 'Оборудование', render: s => <><b>{s.inventoryNumber}</b> {s.equipment}</> },
          { title: 'Бригада', render: s => (s.brigadeNumber ? <>№{s.brigadeNumber}{s.brigadeLoad > 0 && <small> занята, заявок: {s.brigadeLoad}</small>}</> : 'не назначена') },
          { title: 'Состояние', render: s => <Badge code={s.status} labels={L.scheduleStatus} /> },
          { title: '', render: s => can.createPlanned && s.status === 'planned' && <button onClick={e => { e.stopPropagation(); void createRequest(s) }}>Создать заявку</button> }
        ]} />
      )}
      {editing && (
        <Modal title={item ? `${item.typeCode} ${item.inventoryNumber}` : 'Новое плановое ТО'} onClose={() => setEditing(null)}>
          <Form submit="Сохранить" initial={item ? { ...item } : {}} fields={[
            { name: 'equipmentId', label: 'Оборудование', type: 'select', numeric: true, required: true, options: equipment?.items.map(e => [e.id, `${e.inventoryNumber} ${e.name} ${e.model}`]) ?? [] },
            { name: 'typeCode', label: 'Вид ТО', type: 'select', required: true, options: types?.map(t => [t.code, `${t.code} ${t.name}`]) ?? [] },
            { name: 'plannedDate', label: 'Плановая дата', type: 'date', required: true },
            { name: 'brigadeId', label: 'Бригада', type: 'select', numeric: true, options: brigades?.map(b => [b.id, `№${b.number} ${b.specialization}`]) ?? [] }
          ]} onSubmit={async v => {
            if (await act(() => item ? api.put(`schedule/${item.id}`, v) : api.post('schedule', v), 'Сохранено')) { setEditing(null); void reload() }
          }} />
          {item && <button className="link danger" onClick={async () => {
            if (confirm('Удалить из графика?') && await act(() => api.delete(`schedule/${item.id}`), 'Удалено')) { setEditing(null); void reload() }
          }}>Удалить</button>}
        </Modal>
      )}
    </section>
  )
}
