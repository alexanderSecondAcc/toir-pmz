export const roles: Record<string, string> = {
  admin: 'Администратор', chief_engineer: 'Главный инженер', rms_head: 'Начальник РМС', engineer: 'Инженер по ТОиР',
  master: 'Мастер цеха', foreman: 'Бригадир', worker: 'Член бригады'
}
export const requestStatus: Record<string, string> = {
  new: 'Новая', assigned: 'Назначена', in_progress: 'В работе', waiting: 'Ждёт материалы',
  done: 'Выполнена', closed: 'Закрыта', cancelled: 'Отменена'
}
export const requestType: Record<string, string> = { emergency: 'Аварийная', planned: 'Плановая' }
export const priority: Record<string, string> = { high: 'Высокий', medium: 'Средний', low: 'Низкий' }
export const equipmentStatus: Record<string, string> = { active: 'Активно', repair: 'В ремонте', idle: 'В простое', decommissioned: 'Списано' }
export const downtimeReason: Record<string, string> = { planned: 'Плановое ТО', emergency: 'Авария', no_materials: 'Нет материалов', other: 'Прочее' }
export const scheduleStatus: Record<string, string> = { planned: 'Запланировано', in_work: 'Заявка создана', done: 'Выполнено' }
export const reportType: Record<string, string> = { downtime: 'Отчёт по простоям', requests: 'Отчёт по заявкам', materials: 'Расход материалов' }
export const reportStatus: Record<string, string> = { queued: 'В очереди', processing: 'Формируется', ready: 'Готов', failed: 'Ошибка' }

export const date = (s: string | null) => (s ? new Date(s).toLocaleDateString('ru-RU') : '–')
export const dateTime = (s: string | null) =>
  s ? new Date(s).toLocaleString('ru-RU', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }) : '–'
export const num = (n: number) => n.toLocaleString('ru-RU', { maximumFractionDigits: 2 })
/** Дата для input type=date в местном времени. */
export const isoDate = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10)
