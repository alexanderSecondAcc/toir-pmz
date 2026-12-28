import { useEffect, useState } from 'react'
import { query } from '../api'
import { useAuth, useCan } from '../auth'
import { CrudPage } from '../CrudPage'
import * as L from '../labels'
import { useData } from '../live'
import { Badge } from '../ui'
import type { Equipment, Workshop } from '../types'

export function EquipmentPage() {
  const can = useCan()
  const { user } = useAuth()
  const { data: workshops } = useData<Workshop[]>('workshops')
  const [text, setText] = useState('')
  const [filter, setFilter] = useState({ search: '', status: '', workshopId: '' })
  useEffect(() => {
    const t = setTimeout(() => setFilter(f => ({ ...f, search: text })), 300)
    return () => clearTimeout(t)
  }, [text])
  const own = ['master', 'foreman', 'worker'].includes(can.role)
  const options = (workshops ?? []).filter(w => !own || w.id === user!.workshopId).map(w => [w.id, w.name] as [number, string])

  return (
    <CrudPage<Equipment> title="Оборудование" path="equipment" query={`?${query({ ...filter, size: 500 })}`}
      name={e => `${e.inventoryNumber} ${e.name}`} canEdit={can.editEquipment} canDelete={can.manage}
      empty={{ status: 'active', workshopId: own ? user!.workshopId : '' }}
      toolbar={
        <div className="filters">
          <input type="search" placeholder="Инвентарный номер, название, модель" value={text} onChange={e => setText(e.target.value)} />
          <select aria-label="Статус" value={filter.status} onChange={e => setFilter({ ...filter, status: e.target.value })}>
            <option value="">Статус: все</option>{Object.entries(L.equipmentStatus).map(([k, t]) => <option key={k} value={k}>{t}</option>)}
          </select>
          {!own && <select aria-label="Цех" value={filter.workshopId} onChange={e => setFilter({ ...filter, workshopId: e.target.value })}>
            <option value="">Цех: все</option>{options.map(([k, t]) => <option key={k} value={k}>{t}</option>)}
          </select>}
        </div>
      }
      columns={[
        { title: 'Инв. номер', render: e => <b>{e.inventoryNumber}</b> },
        { title: 'Наименование', render: e => <>{e.name}{e.isCritical && <span className="badge high">критичное</span>}</> },
        { title: 'Модель', render: e => e.model },
        { title: 'Цех', render: e => e.workshop },
        { title: 'Введено', render: e => L.date(e.commissionedOn) },
        { title: 'Статус', render: e => <Badge code={e.status} labels={L.equipmentStatus} /> }
      ]}
      fields={item => [
        { name: 'inventoryNumber', label: 'Инвентарный номер', required: true },
        { name: 'name', label: 'Наименование', required: true },
        { name: 'model', label: 'Модель', required: true },
        { name: 'commissionedOn', label: 'Дата ввода', type: 'date', required: true },
        { name: 'workshopId', label: 'Цех', type: 'select', numeric: true, options, required: true },
        {
          name: 'status', label: 'Статус', type: 'select', required: true, hint: '«В ремонте» ставится и снимается заявками автоматически',
          options: Object.entries(L.equipmentStatus).filter(([k]) => k === item?.status || (k !== 'repair' && (k !== 'decommissioned' || can.role === 'chief_engineer')))
        },
        { name: 'isCritical', label: 'Критическое оборудование', type: 'checkbox' }
      ]} />
  )
}
