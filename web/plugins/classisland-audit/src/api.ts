import { request } from 'aglaea-web-sdk'

/**
 * 审计插件的权限点。
 */
export const AuditPermissions = {
  Read: 'classisland.audit.read',
} as const

export type AuditEventType =
  | 'DefaultEvent' | 'AuthorizeSuccess' | 'AuthorizeFailed' | 'AppSettingsUpdated' | 'ClassChangeCompleted'
  | 'ClassPlanUpdated' | 'TimeLayoutUpdated' | 'SubjectUpdated' | 'AppCrashed' | 'AppStarted' | 'AppExited'
  | 'PluginInstalled' | 'PluginUninstalled'

export interface AuditRecord {
  id: number
  clientId: string
  cuid: string
  orgNodeId: string
  clientName: string | null
  event: AuditEventType | string
  details: Record<string, unknown> | null
  timestamp: string
  receivedAt: string
}

export interface AuditPage {
  items: AuditRecord[]
  nextBeforeId: number | null
}

export interface AuditQuery {
  orgNodeId?: string | null
  clientId?: string | null
  event?: string | null
  from?: string | null
  to?: string | null
  beforeId?: number | null
  limit?: number
}

export const auditApi = {
  list: (query: AuditQuery) => request<AuditPage>('/api/v1/classisland/audit', { query: { ...query } }),
}

export const eventLabels: Record<AuditEventType, string> = {
  DefaultEvent: '其他',
  AuthorizeSuccess: '认证成功',
  AuthorizeFailed: '认证失败',
  AppSettingsUpdated: '修改应用设置',
  ClassChangeCompleted: '换课',
  ClassPlanUpdated: '修改课表',
  TimeLayoutUpdated: '修改时间表',
  SubjectUpdated: '修改科目',
  AppCrashed: '应用崩溃',
  AppStarted: '应用启动',
  AppExited: '应用退出',
  PluginInstalled: '安装插件',
  PluginUninstalled: '卸载插件',
}

export function eventLabel(event: string) {
  return eventLabels[event as AuditEventType] ?? event
}

export function eventTagType(event: string): 'error' | 'warning' | 'info' | 'default' {
  switch (event) {
    case 'AuthorizeFailed':
    case 'AppCrashed':
      return 'error'
    case 'PluginInstalled':
    case 'PluginUninstalled':
    case 'AppSettingsUpdated':
      return 'warning'
    case 'ClassChangeCompleted':
    case 'ClassPlanUpdated':
    case 'TimeLayoutUpdated':
    case 'SubjectUpdated':
      return 'info'
    default:
      return 'default'
  }
}

const authorizeLevels = ['无需认证', '用户凭据', '管理员凭据']
const operations: Record<string, string> = { Unspecified: '修改', Add: '新增', Update: '修改', Remove: '删除' }

/**
 * 事件内容的简要说明。`subjectName` 用于把科目 ID 显示为名称。
 */
export function describe(record: AuditRecord, subjectName: (id: string) => string | undefined): string {
  const d = record.details ?? {}
  const str = (key: string) => (typeof d[key] === 'string' ? (d[key] as string) : '')
  const num = (key: string) => (typeof d[key] === 'number' ? (d[key] as number) : 0)
  switch (record.event) {
    case 'AuthorizeSuccess':
    case 'AuthorizeFailed':
      return `认证等级：${authorizeLevels[num('Level')] ?? num('Level')}`
    case 'AppSettingsUpdated':
      return `设置项：${str('PropertyName')}`
    case 'ClassChangeCompleted': {
      const subject = (key: string) => subjectName(str(key)) ?? '未知科目'
      const where = d.WriteToSourceClassPlan ? '（写入原课表）' : '（临时层）'
      return num('ChangeMode') === 0
        ? `交换第 ${num('SourceClassIndex') + 1} 节（${subject('SourceClassSubjectId')}）与第 ${num('TargetClassIndex') + 1} 节（${subject('TargetClassSubjectId')}）${where}`
        : `第 ${num('SourceClassIndex') + 1} 节由 ${subject('SourceClassSubjectId')} 换为 ${subject('TargetClassSubjectId')}${where}`
    }
    case 'ClassPlanUpdated':
    case 'TimeLayoutUpdated':
    case 'SubjectUpdated':
      return `${operations[str('Operation')] ?? str('Operation')}${str('ItemId') ? `：${str('ItemId')}` : ''}`
    case 'PluginInstalled':
    case 'PluginUninstalled':
      return `${str('PluginId')} ${str('Version')}`
    case 'AppCrashed':
      return str('Stacktrace').split('\n')[0] ?? ''
    default:
      return d.raw ? '（无法解析的内容）' : ''
  }
}
