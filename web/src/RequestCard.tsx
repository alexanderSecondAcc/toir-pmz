import { useEffect, useState } from 'react'
import { api, request as call } from './api'
import { useCan } from './auth'
import * as L from './labels'
import { useData } from './live'
import { act, Badge, Form, Modal, toast } from './ui'
import type { Brigade, Material, RequestDetails } from './types'

export function RequestCard({ id, onClose }: { id: number; onClose: () => void }) {
  const can = useCan()
  const { data: d, error, reload } = useData<RequestDetails>(`requests/${id}`)
  const [panel, setPanel] = useState<'complete' | 'writeoff' | 'edit' | null>(null)
  if (!d) return <Modal title="Заявка" onClose={onClose}><p className={error ? 'error' : 'muted'}>{error || 'Загрузка…'}</p></Modal>

  const r = d.request
  const run = async (action: string, body?: unknown, text = 'Готово') => {
    if (await act(() => api.post(`requests/${id}/${action}`, body), text)) { setPanel(null); void reload() }
  }
  const close = () => act(async () => {
    const { nextMaintenance: next } = await api.post<{ nextMaintenance: string | null }>(`requests/${id}/close`)
    toast(next ? `Заявка закрыта. Следующее ТО: ${L.date(next)}` : 'Заявка закрыта')
  }).then(reload)
  const remove = async () => {
    if (confirm(`Удалить заявку ${r.number}?`) && await act(() => api.delete(`requests/${id}`), 'Заявка удалена')) onClose()
  }
  const hours = r.startedAt && r.completedAt ? (Date.parse(r.completedAt) - Date.parse(r.startedAt)) / 3600000 : null
  const working = r.status === 'in_progress' || r.status === 'waiting'

  return (
    <Modal wide title={`${r.number} · ${r.inventoryNumber} ${r.equipment}`} onClose={onClose}>
      <p className="tags">
        <Badge code={r.status} labels={L.requestStatus} /> <Badge code={r.type} labels={L.requestType} /> {r.typeCode} · приоритет {L.priority[r.priority].toLowerCase()} · {r.workshop}
      </p>
      <p className="pre">{r.description}</p>
      <dl>
        {r.cause && <><dt>Причина</dt><dd>{r.cause}</dd></>}
        <dt>Создал</dt><dd>{r.createdBy}, {L.dateTime(r.createdAt)}</dd>
        <dt>Бригада</dt><dd>{r.brigadeNumber ? `№${r.brigadeNumber}` : 'не назначена'}</dd>
        {r.startedAt && <><dt>Начало работ</dt><dd>{L.dateTime(r.startedAt)}</dd></>}
        {r.completedAt && <><dt>Завершение</dt><dd>{L.dateTime(r.completedAt)}</dd></>}
        {d.normHoursMax && <><dt>Норматив</dt><dd>{d.normHoursMin === d.normHoursMax ? d.normHoursMax : `${d.normHoursMin}–${d.normHoursMax}`} ч
          {hours !== null && <>, факт {L.num(Math.round(hours * 10) / 10)} ч{hours > d.normHoursMax && <b className="danger"> превышен</b>}</>}</dd></>}
        {r.latitude !== null && <><dt>Координаты</dt><dd>{r.latitude.toFixed(5)}, {r.longitude?.toFixed(5)}</dd></>}
        {r.report && <><dt>Отчёт</dt><dd className="pre">{r.report}</dd></>}
      </dl>

      <div className="actions">
        {can.assign && (r.status === 'new' || r.status === 'assigned') && <Assign key={r.brigadeId} current={r.brigadeId} workshopId={r.workshopId} onAssign={b => run('assign', { brigadeId: b }, 'Бригада назначена')} />}
        {can.start && r.status === 'assigned' && <button className="primary" onClick={() => run('start', undefined, 'Работы начаты')}>Начать работы</button>}
        {can.start && r.status === 'waiting' && <button className="primary" onClick={() => run('start', undefined, 'Работы продолжены')}>Продолжить работы</button>}
        {can.complete && r.status === 'in_progress' && <button className="primary" onClick={() => setPanel('complete')}>Завершить</button>}
        {can.writeOff && working && <button onClick={() => setPanel('writeoff')}>Списать материал</button>}
        {can.wait && r.status === 'in_progress' && <button onClick={() => run('wait', undefined, 'Отмечено: нет материалов')}>Нет материалов</button>}
        {can.close && r.status === 'done' && <><button className="primary" onClick={() => void close()}>Закрыть заявку</button><button onClick={() => run('rework', undefined, 'Возвращена в работу')}>На доработку</button></>}
        {can.assign && r.status !== 'closed' && r.status !== 'cancelled' && <button onClick={() => setPanel('edit')}>Изменить</button>}
        {can.close && ['new', 'assigned', 'waiting'].includes(r.status) && <button className="danger" onClick={() => confirm('Отменить заявку?') && void run('cancel', undefined, 'Заявка отменена')}>Отменить</button>}
        {can.manage && r.status === 'cancelled' && <button className="danger" onClick={() => void remove()}>Удалить</button>}
      </div>

      {panel === 'complete' && r.status === 'in_progress' && (
        <div className="panel"><Form submit="Завершить работы" initial={{}} fields={[
          { name: 'report', label: 'Отчёт о выполненных работах', type: 'textarea', required: true }
        ]} onSubmit={v => run('complete', v, 'Работы завершены')} /></div>
      )}
      {panel === 'edit' && (
        <div className="panel"><Form submit="Сохранить" initial={{ priority: r.priority, description: r.description, cause: r.cause }} fields={[
          { name: 'description', label: 'Описание', type: 'textarea', required: true },
          { name: 'cause', label: 'Причина' },
          { name: 'priority', label: 'Приоритет', type: 'select', options: Object.entries(L.priority), required: true }
        ]} onSubmit={async v => { if (await act(() => api.put(`requests/${id}`, v), 'Сохранено')) { setPanel(null); void reload() } }} /></div>
      )}
      {panel === 'writeoff' && working && <WriteOff id={id} onDone={() => { setPanel(null); void reload() }} />}

      {d.writeoffs.length > 0 && <><h3>Списанные материалы</h3>
        <ul className="plain">{d.writeoffs.map(w => <li key={w.id}>{w.material}: <b>{L.num(w.quantity)} {w.unit}</b> <small>{w.comment} · {w.createdBy}, {L.dateTime(w.createdAt)}</small></li>)}</ul></>}
      <Photos id={id} ids={d.photoIds} canAdd={can.create && r.status !== 'closed'} onAdded={reload} />
      <h3>История</h3>
      <ul className="plain">{d.history.map((h, i) => <li key={i}>{L.dateTime(h.changedAt)} <b>{L.requestStatus[h.newStatus]}</b> <small>{h.changedBy}</small></li>)}</ul>
    </Modal>
  )
}

function Assign({ current, workshopId, onAssign }: { current: number | null; workshopId: number; onAssign: (id: number) => void }) {
  const { data } = useData<Brigade[]>('brigades')
  const can = useCan()
  const [value, setValue] = useState<number | null>(null)
  const list = data?.filter(b => can.role !== 'master' || b.workshopId === workshopId) ?? []
  const selected = value ?? current ?? list.find(b => b.workshopId === workshopId)?.id
  if (!selected) return null
  return (
    <span className="assign">
      <select aria-label="Бригада" value={selected} onChange={e => setValue(Number(e.target.value))}>
        {list.map(b => <option key={b.id} value={b.id}>№{b.number} {b.specialization}</option>)}
      </select>
      <button className={current ? '' : 'primary'} disabled={selected === current} onClick={() => onAssign(selected)}>{current ? 'Сменить бригаду' : 'Назначить'}</button>
    </span>
  )
}

function WriteOff({ id, onDone }: { id: number; onDone: () => void }) {
  const { data } = useData<Material[]>('materials')
  return (
    <div className="panel"><Form submit="Списать" initial={{}} fields={[
      { name: 'materialId', label: 'Материал', type: 'select', numeric: true, required: true, options: data?.map(m => [m.id, `${m.code} ${m.name}, остаток ${L.num(m.stock)} ${m.unit}`]) ?? [] },
      { name: 'quantity', label: 'Количество', type: 'number', required: true, min: 0.01 },
      { name: 'comment', label: 'Комментарий', required: true }
    ]} onSubmit={async v => {
      const ok = await act(async () => {
        const res = await api.post<{ stockLeft: number; isLow: boolean }>(`requests/${id}/writeoffs`, v)
        toast(`Списано, остаток ${L.num(res.stockLeft)}${res.isLow ? '. Остаток ниже минимума!' : ''}`, res.isLow ? 'error' : 'ok')
      })
      if (ok) onDone()
    }} /></div>
  )
}

function Photos({ id, ids, canAdd, onAdded }: { id: number; ids: number[]; canAdd: boolean; onAdded: () => void }) {
  const [urls, setUrls] = useState<string[]>([])
  const key = ids.join()
  useEffect(() => {
    let created: string[] = []
    let alive = true
    void Promise.all(ids.map(async p => URL.createObjectURL(await (await call('GET', `requests/${id}/photos/${p}`)).blob())))
      .then(u => { created = u; alive ? setUrls(u) : u.forEach(URL.revokeObjectURL) }, () => {})
    return () => { alive = false; created.forEach(URL.revokeObjectURL) }
  }, [id, key])

  async function add(file?: File) {
    if (!file) return
    const form = new FormData()
    form.append('file', file)
    if (await act(() => call('POST', `requests/${id}/photos`, form), 'Фото добавлено')) onAdded()
  }
  if (!canAdd && !ids.length) return null
  return (
    <>
      <h3>Фото</h3>
      <div className="photos">
        {urls.map(u => <a key={u} href={u} target="_blank" rel="noreferrer"><img src={u} alt="Фото к заявке" /></a>)}
        {canAdd && <label className="button">Добавить фото<input type="file" accept="image/jpeg,image/png" hidden onChange={e => { void add(e.target.files?.[0]); e.target.value = '' }} /></label>}
      </div>
    </>
  )
}
