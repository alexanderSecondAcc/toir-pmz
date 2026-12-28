import { useEffect, useState } from 'react'
import { NavLink, Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { useAuth, useCan } from './auth'
import { roles } from './labels'
import { startLive } from './live'
import { Bell } from './Bell'
import { AuditPage } from './pages/Audit'
import { DashboardPage } from './pages/Dashboard'
import { EquipmentPage } from './pages/Equipment'
import { LoginPage } from './pages/Login'
import { MaterialsPage, ReferencesPage, UsersPage } from './pages/References'
import { ReportsPage } from './pages/Reports'
import { RequestsPage } from './pages/Requests'
import { SchedulePage } from './pages/Schedule'

export function App() {
  const { user, ready } = useAuth()
  if (!ready) return null
  return user ? <Shell key={user.id} /> : <LoginPage />
}

function Shell() {
  const { user, logout } = useAuth()
  const can = useCan()
  const [menu, setMenu] = useState(false)
  const { pathname } = useLocation()
  useEffect(startLive, [])
  useEffect(() => setMenu(false), [pathname])

  const links: [string, string, boolean][] = [
    ['/', 'Сводка', true], ['/requests', 'Заявки', true], ['/equipment', 'Оборудование', true], ['/schedule', 'График ТО', true],
    ['/materials', 'Материалы', true], ['/reports', 'Отчёты', can.reports], ['/references', 'Справочники', can.references],
    ['/users', 'Пользователи', can.users], ['/audit', 'Журнал операций', can.references]
  ]
  return (
    <div className="shell">
      <aside className={menu ? 'open' : ''}>
        <div className="brand"><img src="/icon.svg" alt="" width="28" /><div>ТОиР<small>АО «ПМЗ»</small></div></div>
        <nav>{links.filter(l => l[2]).map(([to, text]) => <NavLink key={to} to={to} end={to === '/'}>{text}</NavLink>)}</nav>
        <div className="me"><b>{user!.fullName}</b><small>{roles[user!.role]}</small><button onClick={() => void logout()}>Выйти</button></div>
      </aside>
      {menu && <div className="shade" onClick={() => setMenu(false)} />}
      <main>
        <div className="topbar"><button className="burger" aria-label="Меню" onClick={() => setMenu(true)}>☰</button><Bell /></div>
        <Routes>
          <Route path="/" element={<DashboardPage />} />
          <Route path="/requests" element={<RequestsPage />} />
          <Route path="/equipment" element={<EquipmentPage />} />
          <Route path="/schedule" element={<SchedulePage />} />
          <Route path="/materials" element={<MaterialsPage />} />
          {can.reports && <Route path="/reports" element={<ReportsPage />} />}
          {can.references && <Route path="/references" element={<ReferencesPage />} />}
          {can.references && <Route path="/audit" element={<AuditPage />} />}
          {can.users && <Route path="/users" element={<UsersPage />} />}
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </main>
    </div>
  )
}
