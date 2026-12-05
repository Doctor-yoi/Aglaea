import { request, type JsonSchema } from 'aglaea-web-sdk'

/**
 * 集控通知插件的权限点。
 */
export const NotificationPermissions = {
  Send: 'classisland.notifications.send',
} as const

export interface NotificationContent {
  mask: string
  content: string
  durationSeconds: number
  repeatCount: number
  isEmergency: boolean
  isSpeechEnabled: boolean
  isEffectEnabled: boolean
  isSoundEnabled: boolean
  isTopmost: boolean
}

export type Recurrence = 'Once' | 'Weekly'

export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

export interface NotificationTargets {
  orgNodeIds: string[]
  clientIds: string[]
}

export interface SaveScheduleRequest extends NotificationTargets {
  name: string
  notification: NotificationContent
  recurrence: Recurrence
  runAt: string | null
  /**
   * `HH:mm:ss`。
   */
  timeOfDay: string | null
  daysOfWeek: DayOfWeek[]
  timeZone: string | null
  isEnabled: boolean
}

export interface NotificationSchedule extends NotificationTargets {
  id: string
  name: string
  notification: NotificationContent
  recurrence: Recurrence
  runAt: string | null
  timeOfDay: string | null
  daysOfWeek: DayOfWeek[]
  timeZone: string
  isEnabled: boolean
  nextRunAt: string | null
  lastRunAt: string | null
  createdAt: string
  updatedAt: string
}

export type DeliveryStatus = 'Sent' | 'Offline' | 'Unsupported'

export interface NotificationDelivery {
  clientId: string
  name: string
  status: DeliveryStatus
}

export interface NotificationRecord extends NotificationTargets {
  id: string
  scheduleId: string | null
  scheduleName: string | null
  sentBy: string | null
  sentAt: string
  notification: NotificationContent
  deliveries: NotificationDelivery[]
}

const base = '/api/v1/classisland/notifications'

export const notificationApi = {
  send: (notification: NotificationContent, targets: Partial<NotificationTargets>) =>
    request<NotificationRecord>(`${base}/send`, { method: 'POST', body: { notification, ...targets } }),
  schedules: () => request<NotificationSchedule[]>(`${base}/schedules`),
  createSchedule: (body: SaveScheduleRequest) =>
    request<NotificationSchedule>(`${base}/schedules`, { method: 'POST', body }),
  updateSchedule: (id: string, body: SaveScheduleRequest) =>
    request<NotificationSchedule>(`${base}/schedules/${id}`, { method: 'PUT', body }),
  removeSchedule: (id: string) => request<void>(`${base}/schedules/${id}`, { method: 'DELETE' }),
  records: (scheduleId?: string, limit = 50) =>
    request<NotificationRecord[]>(`${base}/records`, { query: { scheduleId, limit } }),
}

export const deliveryStatusLabels: Record<DeliveryStatus, string> = {
  Sent: '已发送',
  Offline: '不在线',
  Unsupported: '不支持',
}

export const dayLabels: Record<DayOfWeek, string> = {
  Monday: '周一',
  Tuesday: '周二',
  Wednesday: '周三',
  Thursday: '周四',
  Friday: '周五',
  Saturday: '周六',
  Sunday: '周日',
}

export const weekdays: DayOfWeek[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday']
export const allDays: DayOfWeek[] = [...weekdays, 'Saturday', 'Sunday']

export function defaultContent(): NotificationContent {
  return {
    mask: '',
    content: '',
    durationSeconds: 10,
    repeatCount: 1,
    isEmergency: false,
    isSpeechEnabled: false,
    isEffectEnabled: true,
    isSoundEnabled: true,
    isTopmost: true,
  }
}

/**
 * 客户端操作“发送通知”的表单。
 */
export const notificationSchema: JsonSchema = {
  type: 'object',
  required: ['content'],
  properties: {
    mask: { type: 'string', title: '标题', description: '通知开头显示的标题，留空时显示“集控通知”', maxLength: 64 },
    content: { type: 'string', title: '正文', maxLength: 2000, 'x-widget': 'textarea' },
    durationSeconds: { type: 'number', title: '单次显示时长（秒）', minimum: 1, maximum: 600, default: 10 },
    repeatCount: { type: 'integer', title: '重复次数', minimum: 1, maximum: 20, default: 1 },
    isEmergency: { type: 'boolean', title: '紧急通知（插队显示）', default: false },
    isSoundEnabled: { type: 'boolean', title: '提示音', default: true },
    isEffectEnabled: { type: 'boolean', title: '提醒特效', default: true },
    isSpeechEnabled: { type: 'boolean', title: '朗读', default: false },
    isTopmost: { type: 'boolean', title: '置顶显示', default: true },
  },
}

/**
 * 用于发送记录等处的简短摘要。
 */
export function contentSummary(c: NotificationContent) {
  return c.mask ? `${c.mask}：${c.content}` : c.content
}

export function deliveryCounts(deliveries: NotificationDelivery[]) {
  const sent = deliveries.filter((d) => d.status === 'Sent').length
  return { sent, total: deliveries.length, skipped: deliveries.length - sent }
}
