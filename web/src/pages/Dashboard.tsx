import { Link, useNavigate } from 'react-router-dom'
import * as L from '../labels'
import { useData } from '../live'
import { Bars, Table } from '../ui'
import type { Dashboard } from '../types'

export function DashboardPage() {
  const { data: d, error } = useData<Dashboard>('dashboard')
  const navigate = useNavigate()
  if (error) return <p className="error">{error}</p>
  if (!d) return <p className="muted">Загрузка…</p>
  return (
    <section>
      <div className="head"><h1>Сводка</h1><Link className="button primary" to="/requests?new=1">Сообщить об аварии</Link></div>
      <div className="kpi">
        <Link to="/requests?openOnly=true"><b>{d.openRequests}</b>открытых заявок</Link>
        <Link to="/requests?openOnly=true&type=emergency" className={d.emergencyRequests ? 'alert' : ''}><b>{d.emergencyRequests}</b>из них аварийных</Link>
        <Link to="/equipment"><b>{d.equipmentActive} / {d.equipmentTotal}</b>оборудования в строю</Link>
        <div><b>{L.num(d.downtimeHours30)} ч</b>простоев за 30 дней</div>
        <Link to="/materials" className={d.lowMaterials ? 'alert' : ''}><b>{d.lowMaterials}</b>материалов на исходе</Link>
      </div>
      <div className="grid">
        <div className="card"><h2>Заявки по статусам</h2><Bars items={d.requestsByStatus} labels={L.requestStatus} /></div>
        <div className="card"><h2>Причины простоев, 30 дней</h2><Bars items={d.downtimeByReason} labels={L.downtimeReason} unit="ч" /></div>
        <div className="card"><h2>Простои по цехам, 30 дней</h2><Bars items={d.downtimeByWorkshop} unit="ч" /></div>
        <div className="card"><h2>Ближайшие ТО</h2>
          <Table rows={d.upcoming} rowKey={s => s.id} onRow={() => navigate('/schedule')} empty="Плановых ТО нет" columns={[
            { title: 'Дата', render: s => L.date(s.plannedDate) }, { title: 'Вид', render: s => s.typeCode },
            { title: 'Оборудование', render: s => `${s.inventoryNumber} ${s.equipment}` }
          ]} />
        </div>
      </div>
    </section>
  )
}
