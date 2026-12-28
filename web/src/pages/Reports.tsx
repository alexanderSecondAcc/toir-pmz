import { useState, type FormEvent } from 'react'
import { api, download } from '../api'
import { useCan } from '../auth'
import * as L from '../labels'
import { useData } from '../live'
import { act, Badge, Bars, Modal, Table } from '../ui'
import type { Report, ReportData, Workshop } from '../types'

export function ReportsPage() {
  const can = useCan()
  const now = new Date()
  const { data, error, reload } = useData<Report[]>('reports')
  const { data: workshops } = useData<Workshop[]>('workshops')
  const [view, setView] = useState<Report | null>(null)
  const [f, setF] = useState({ type: 'downtime', format: 'pdf', from: L.isoDate(new Date(now.getFullYear(), now.getMonth() - 2, 1)), to: L.isoDate(now), workshopId: '' })
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value })

  async function create(e: FormEvent) {
    e.preventDefault()
    if (await act(() => api.post('reports', { ...f, workshopId: f.workshopId ? Number(f.workshopId) : null }), 'Отчёт формируется')) void reload()
  }
  return (
    <section>
      <div className="head"><h1>Отчёты</h1></div>
      <form className="filters" onSubmit={create}>
        <select aria-label="Тип отчёта" value={f.type} onChange={set('type')}>{Object.entries(L.reportType).map(([k, t]) => <option key={k} value={k}>{t}</option>)}</select>
        <label className="inline">с <input type="date" required value={f.from} onChange={set('from')} /></label>
        <label className="inline">по <input type="date" required min={f.from} value={f.to} onChange={set('to')} /></label>
        {can.role !== 'master' && <select aria-label="Цех" value={f.workshopId} onChange={set('workshopId')}><option value="">Все цеха</option>{workshops?.map(w => <option key={w.id} value={w.id}>{w.name}</option>)}</select>}
        <select aria-label="Формат" value={f.format} onChange={set('format')}><option value="pdf">PDF</option><option value="xlsx">XLSX</option></select>
        <button className="primary">Сформировать</button>
      </form>
      {error ? <p className="error">{error}</p> : (
        <Table rows={data} rowKey={r => r.id} empty="Отчётов пока нет. Выберите период и нажмите «Сформировать»." columns={[
          { title: 'Отчёт', render: r => L.reportType[r.type] },
          { title: 'Период', render: r => `${L.date(r.from)} – ${L.date(r.to)}` },
          { title: 'Цех', render: r => workshops?.find(w => w.id === r.workshopId)?.shortName ?? 'Все' },
          { title: 'Создан', render: r => L.dateTime(r.createdAt) },
          { title: 'Состояние', render: r => <Badge code={r.status} labels={L.reportStatus} /> },
          { title: '', render: r => <span className="row-actions">
              {r.status === 'ready' && <><button onClick={() => setView(r)}>Открыть</button><button onClick={() => act(() => download(`reports/${r.id}/file`))}>Скачать {r.format.toUpperCase()}</button></>}
              <button className="link danger" onClick={() => act(() => api.delete(`reports/${r.id}`), 'Удалено').then(reload)}>Удалить</button>
            </span> }
        ]} />
      )}
      {view && <ReportView id={view.id} onClose={() => setView(null)} />}
    </section>
  )
}

function ReportView({ id, onClose }: { id: number; onClose: () => void }) {
  const { data: d } = useData<ReportData>(`reports/${id}/data`)
  return (
    <Modal wide title={d?.title ?? 'Отчёт'} onClose={onClose}>
      {!d ? <p className="muted">Загрузка…</p> : (
        <div className="report">
          <p>{d.period}. {d.workshop} <button className="no-print" onClick={() => window.print()}>Печать</button></p>
          <div className="kpi">{d.totals.map(t => <div key={t.label}><b>{L.num(t.value)}</b>{t.label}</div>)}</div>
          {d.charts.map(c => <div key={c.title}><h3>{c.title}</h3><Bars items={c.items} unit={c.unit} /></div>)}
          <h3>Подробно</h3>
          <Table rows={d.rows.map((cells, i) => ({ cells, i }))} rowKey={r => r.i} empty="Нет данных за период"
            columns={d.columns.map((title, i) => ({ title, right: d.rows.some(r => typeof r[i] === 'number'), render: (r: { cells: (string | number | null)[] }) => { const v = r.cells[i]; return typeof v === 'number' ? L.num(v) : v ?? '–' } }))} />
        </div>
      )}
    </Modal>
  )
}
