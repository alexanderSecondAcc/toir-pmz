import { useState, type FormEvent } from 'react'
import { api } from './api'
import { useCan } from './auth'
import * as L from './labels'
import { useData } from './live'
import { act, Modal } from './ui'
import type { Brigade, Equipment, MaintenanceType, Paged, Request } from './types'

/** По умолчанию срочная авария; бригада цеха подставляется сама. Обязательны только оборудование и описание. */
export function NewRequest({ onClose, onCreated }: { onClose: () => void; onCreated: (id: number) => void }) {
  const can = useCan()
  const { data: equipment } = useData<Paged<Equipment>>('equipment?size=500')
  const { data: brigades } = useData<Brigade[]>('brigades')
  const { data: types } = useData<MaintenanceType[]>('maintenance-types')
  const [clientId] = useState(() => crypto.randomUUID?.() ?? undefined)   // двойное нажатие не создаст две заявки
  const [busy, setBusy] = useState(false)
  const [f, setF] = useState({ equipmentId: '', type: 'emergency', typeCode: 'TP', priority: 'high', description: '', cause: '', brigadeId: '' })
  const item = equipment?.items.find(e => String(e.id) === f.equipmentId)

  const pickEquipment = (id: string) => {
    const e = equipment?.items.find(x => String(x.id) === id)
    setF({ ...f, equipmentId: id, brigadeId: String(brigades?.find(b => b.workshopId === e?.workshopId)?.id ?? '') })
  }
  const pickType = (type: string) => setF({ ...f, type, ...(type === 'emergency' ? { typeCode: 'TP', priority: 'high' } : { typeCode: 'TO-1', priority: 'medium' }) })

  async function send(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    let id = 0
    const ok = await act(async () => {
      id = (await api.post<Request>('requests', {
        ...f, clientId, equipmentId: Number(f.equipmentId), brigadeId: f.brigadeId ? Number(f.brigadeId) : null, cause: f.cause || null
      })).id
    }, 'Заявка создана')
    setBusy(false)
    if (ok) onCreated(id)
  }

  return (
    <Modal title="Новая заявка" onClose={onClose}>
      <form onSubmit={send}>
        {can.createPlanned && (
          <div className="segmented">{Object.entries(L.requestType).map(([k, t]) =>
            <label key={k}><input type="radio" name="type" checked={f.type === k} onChange={() => pickType(k)} />{t}</label>)}
          </div>
        )}
        <label><span>Оборудование *</span>
          <select required autoFocus value={f.equipmentId} onChange={e => pickEquipment(e.target.value)}>
            <option value="">Не выбрано</option>
            {equipment?.items.filter(e => e.status !== 'decommissioned').map(e => <option key={e.id} value={e.id}>{e.inventoryNumber} {e.name} {e.model}</option>)}
          </select>
          {item && item.status !== 'active' && <small>Сейчас: {L.equipmentStatus[item.status].toLowerCase()}</small>}
        </label>
        <label><span>Что случилось *</span><textarea required minLength={5} rows={3} value={f.description} onChange={e => setF({ ...f, description: e.target.value })} /></label>
        <label><span>Причина</span><input value={f.cause} onChange={e => setF({ ...f, cause: e.target.value })} /></label>
        <div className="cols">
          <label><span>Вид работ</span><select value={f.typeCode} onChange={e => setF({ ...f, typeCode: e.target.value })}>
            {types?.filter(t => f.type === 'planned' || !t.periodDays).map(t => <option key={t.code} value={t.code}>{t.code} {t.name}</option>)}</select></label>
          <label><span>Приоритет</span><select value={f.priority} onChange={e => setF({ ...f, priority: e.target.value })}>
            {Object.entries(L.priority).map(([k, t]) => <option key={k} value={k}>{t}</option>)}</select></label>
          {can.assign && <label><span>Бригада</span><select value={f.brigadeId} onChange={e => setF({ ...f, brigadeId: e.target.value })}>
            <option value="">Назначить позже</option>
            {brigades?.filter(b => can.role !== 'master' || b.workshopId === equipment?.items[0]?.workshopId)
              .map(b => <option key={b.id} value={b.id}>№{b.number} {b.specialization}</option>)}</select></label>}
        </div>
        <footer><button className="primary" disabled={busy}>Создать</button></footer>
      </form>
    </Modal>
  )
}
