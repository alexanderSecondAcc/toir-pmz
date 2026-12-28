// Соответствуют DTO из src/Contracts/Models.cs
export type Role = 'admin' | 'chief_engineer' | 'rms_head' | 'engineer' | 'master' | 'foreman' | 'worker'

export interface User {
  id: number; email: string; fullName: string; role: Role
  workshopId: number | null; brigadeId: number | null; isActive: boolean
}
export interface Paged<T> { items: T[]; total: number }
export interface Workshop { id: number; number: number; name: string; shortName: string; purpose?: string; chief?: string; master?: string }
export interface Brigade { id: number; number: number; specialization: string; headcount: number; workshopId: number }
export interface MaintenanceType { code: string; name: string; periodDays: number | null; description?: string }
export interface Norm { id: number; model: string; typeCode: string; hoursMin: number; hoursMax: number }
export interface Material { id: number; code: string; name: string; unit: string; stock: number; minStock: number; location?: string }
export interface Equipment {
  id: number; inventoryNumber: string; name: string; model: string; commissionedOn: string
  status: string; workshopId: number; workshop: string; isCritical: boolean
}
export interface Request {
  id: number; number: string; equipmentId: number; inventoryNumber: string; equipment: string
  workshopId: number; workshop: string; type: string; typeCode: string; priority: string; status: string
  description: string; cause: string | null; brigadeId: number | null; brigadeNumber: number | null; report: string | null
  latitude: number | null; longitude: number | null; createdBy: string; createdAt: string
  startedAt: string | null; completedAt: string | null; closedAt: string | null
}
export interface Writeoff { id: number; material: string; unit: string; quantity: number; comment: string; createdBy: string; createdAt: string }
export interface RequestDetails {
  request: Request; normHoursMin: number | null; normHoursMax: number | null
  history: { oldStatus: string | null; newStatus: string; changedBy: string; changedAt: string }[]
  writeoffs: Writeoff[]; photoIds: number[]
}
export interface ScheduleItem {
  id: number; equipmentId: number; inventoryNumber: string; equipment: string; workshopId: number
  typeCode: string; plannedDate: string; brigadeId: number | null; brigadeNumber: number | null; status: string; brigadeLoad: number
}
export interface ChartItem { label: string; value: number }
export interface Dashboard {
  openRequests: number; emergencyRequests: number; equipmentActive: number; equipmentTotal: number
  downtimeHours30: number; lowMaterials: number; requestsByStatus: ChartItem[]
  downtimeByWorkshop: ChartItem[]; downtimeByReason: ChartItem[]; upcoming: ScheduleItem[]
}
export interface Report {
  id: number; type: string; format: string; from: string; to: string; workshopId: number | null
  status: string; createdAt: string; completedAt: string | null
}
export interface ReportData {
  title: string; period: string; workshop: string; totals: ChartItem[]
  charts: { title: string; unit: string; items: ChartItem[] }[]
  columns: string[]; rows: (string | number | null)[][]
}
export interface Notification { id: number; type: string; title: string; text: string; entityId: number | null; createdAt: string; isRead: boolean }
export interface AuditRow { id: number; at: string; service: string; userName: string | null; method: string; path: string; status: number; ip: string | null }
export interface LiveEvent { type: string; title: string; text: string; entityId: number | null }
