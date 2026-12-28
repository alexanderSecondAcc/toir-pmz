import { useState } from 'react'
import { useCan } from '../auth'
import { CrudPage } from '../CrudPage'
import * as L from '../labels'
import { useData } from '../live'
import type { Brigade, MaintenanceType, Material, Norm, User, Workshop } from '../types'

export function MaterialsPage() {
  const can = useCan()
  return (
    <CrudPage<Material> title="Материалы и запчасти" path="materials" name={m => m.name} canEdit={can.references} canDelete={can.references} empty={{}}
      columns={[
        { title: 'Код', render: m => <b>{m.code}</b> }, { title: 'Наименование', render: m => m.name },
        { title: 'Остаток', right: true, render: m => <>{m.stock <= m.minStock && <span className="badge high">на исходе</span>} {L.num(m.stock)} {m.unit}</> },
        { title: 'Минимум', right: true, render: m => `${L.num(m.minStock)} ${m.unit}` }, { title: 'Место хранения', render: m => m.location }
      ]}
      fields={() => [
        { name: 'code', label: 'Код', required: true }, { name: 'name', label: 'Наименование', required: true },
        { name: 'unit', label: 'Единица измерения', required: true }, { name: 'stock', label: 'Остаток', type: 'number', min: 0, required: true },
        { name: 'minStock', label: 'Минимальный остаток', type: 'number', min: 0, required: true }, { name: 'location', label: 'Место хранения' }
      ]} />
  )
}

export function ReferencesPage() {
  const [tab, setTab] = useState('workshops')
  const { data: workshops } = useData<Workshop[]>('workshops')
  const { data: types } = useData<MaintenanceType[]>('maintenance-types')
  const tabs = { workshops: 'Цеха', brigades: 'Бригады', types: 'Виды ТО', norms: 'Нормативы' }
  const rights = { canEdit: true, canDelete: true, empty: {} }
  return (
    <>
      <div className="tabs">{Object.entries(tabs).map(([k, t]) => <button key={k} className={k === tab ? 'active' : ''} onClick={() => setTab(k)}>{t}</button>)}</div>
      {tab === 'workshops' && <CrudPage<Workshop> {...rights} title="Цеха" path="workshops" name={w => w.name}
        columns={[{ title: '№', render: w => w.number }, { title: 'Название', render: w => `${w.name} (${w.shortName})` }, { title: 'Начальник', render: w => w.chief }, { title: 'Мастер', render: w => w.master }]}
        fields={() => [{ name: 'number', label: 'Номер', type: 'number', required: true }, { name: 'name', label: 'Название', required: true }, { name: 'shortName', label: 'Сокращение', required: true },
          { name: 'purpose', label: 'Назначение', type: 'textarea' }, { name: 'chief', label: 'Начальник цеха' }, { name: 'master', label: 'Мастер цеха' }]} />}
      {tab === 'brigades' && <CrudPage<Brigade> {...rights} title="Бригады" path="brigades" name={b => `Бригада №${b.number}`}
        columns={[{ title: '№', render: b => b.number }, { title: 'Специализация', render: b => b.specialization }, { title: 'Человек', render: b => b.headcount }, { title: 'Цех', render: b => workshops?.find(w => w.id === b.workshopId)?.name }]}
        fields={() => [{ name: 'number', label: 'Номер', type: 'number', required: true }, { name: 'specialization', label: 'Специализация', required: true }, { name: 'headcount', label: 'Численность', type: 'number', required: true },
          { name: 'workshopId', label: 'Цех', type: 'select', numeric: true, required: true, options: workshops?.map(w => [w.id, w.name]) ?? [] }]} />}
      {tab === 'types' && <CrudPage<MaintenanceType> {...rights} title="Виды ТО и ремонта" path="maintenance-types" keyName="code" name={t => t.code}
        columns={[{ title: 'Код', render: t => <b>{t.code}</b> }, { title: 'Название', render: t => t.name }, { title: 'Период', render: t => (t.periodDays ? `${t.periodDays} дней` : 'по факту') }, { title: 'Описание', render: t => t.description }]}
        fields={item => [...(item ? [] : [{ name: 'code', label: 'Код', required: true }]), { name: 'name', label: 'Название', required: true }, { name: 'periodDays', label: 'Период, дней', type: 'number', hint: 'Пусто: по факту отказа или износа' }, { name: 'description', label: 'Описание', type: 'textarea' }]} />}
      {tab === 'norms' && <CrudPage<Norm> {...rights} title="Нормативы времени" path="norms" name={n => `${n.model} ${n.typeCode}`}
        columns={[{ title: 'Модель', render: n => n.model }, { title: 'Вид', render: n => n.typeCode }, { title: 'Часы', right: true, render: n => (n.hoursMin === n.hoursMax ? n.hoursMax : `${n.hoursMin}–${n.hoursMax}`) }]}
        fields={() => [{ name: 'model', label: 'Модель', required: true }, { name: 'typeCode', label: 'Вид ТО', type: 'select', required: true, options: types?.map(t => [t.code, `${t.code} ${t.name}`]) ?? [] },
          { name: 'hoursMin', label: 'Часов, от', type: 'number', required: true, min: 0.1 }, { name: 'hoursMax', label: 'Часов, до', type: 'number', required: true, min: 0.1 }]} />}
    </>
  )
}

export function UsersPage() {
  const { data: workshops } = useData<Workshop[]>('workshops')
  const { data: brigades } = useData<Brigade[]>('brigades')
  return (
    <CrudPage<User> title="Пользователи" path="users" name={u => u.fullName} canEdit canDelete empty={{ isActive: true, role: 'worker' }}
      columns={[
        { title: 'ФИО', render: u => <b>{u.fullName}</b> }, { title: 'Email', render: u => u.email }, { title: 'Роль', render: u => L.roles[u.role] },
        { title: 'Цех', render: u => workshops?.find(w => w.id === u.workshopId)?.shortName ?? '–' },
        { title: 'Бригада', render: u => brigades?.find(b => b.id === u.brigadeId)?.number ?? '–' },
        { title: 'Доступ', render: u => (u.isActive ? 'Активен' : <span className="badge high">ждёт активации</span>) }
      ]}
      fields={item => [
        { name: 'fullName', label: 'ФИО', required: true }, { name: 'email', label: 'Email', type: 'email', required: true },
        { name: 'role', label: 'Роль', type: 'select', required: true, options: Object.entries(L.roles) },
        { name: 'workshopId', label: 'Цех', type: 'select', numeric: true, options: workshops?.map(w => [w.id, w.name]) ?? [], hint: 'Нужен мастеру, бригадиру и члену бригады' },
        { name: 'brigadeId', label: 'Бригада', type: 'select', numeric: true, options: brigades?.map(b => [b.id, `№${b.number}`]) ?? [] },
        { name: 'password', label: item ? 'Новый пароль' : 'Пароль', type: 'password', required: !item, hint: item ? 'Пусто: оставить прежний' : 'Не менее 8 символов, буквы разного регистра и цифра' },
        { name: 'isActive', label: 'Доступ разрешён', type: 'checkbox' }
      ]} />
  )
}
