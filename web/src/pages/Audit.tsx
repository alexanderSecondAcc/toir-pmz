import { useState } from 'react'
import { query } from '../api'
import * as L from '../labels'
import { useData } from '../live'
import { Pager, Table } from '../ui'
import type { AuditRow, Paged } from '../types'

export function AuditPage() {
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const { data, error } = useData<Paged<AuditRow>>(`audit?${query({ page, search, size: 50 })}`)
  return (
    <section>
      <div className="head"><h1>Журнал операций</h1></div>
      <form className="filters" onSubmit={e => { e.preventDefault(); setSearch(String(new FormData(e.currentTarget).get('q'))); setPage(1) }}>
        <input type="search" name="q" placeholder="Пользователь или адрес" /><button>Найти</button>
      </form>
      {error ? <p className="error">{error}</p> : <Table rows={data?.items} rowKey={a => a.id} columns={[
        { title: 'Время', render: a => L.dateTime(a.at) }, { title: 'Пользователь', render: a => a.userName || '–' },
        { title: 'Операция', render: a => <code>{a.method} {a.path}</code> }, { title: 'Сервис', render: a => a.service },
        { title: 'Код', render: a => <span className={a.status >= 400 ? 'danger' : ''}>{a.status}</span> }, { title: 'IP', render: a => a.ip }
      ]} />}
      {data && <Pager page={page} size={50} total={data.total} onPage={setPage} />}
    </section>
  )
}
