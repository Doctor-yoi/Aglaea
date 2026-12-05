import { request } from 'aglaea-web-sdk'

/**
 * 诊断插件的权限点。
 */
export const DiagnosticsPermissions = {
  Pull: 'classisland.diagnostics.pull',
} as const

export type SnapshotType = 'AppSettings' | 'Profile' | 'CurrentComponent' | 'CurrentAutomation' | 'Logs' | 'PluginList'

export const snapshotTypes: { type: SnapshotType, label: string, capability: string }[] = [
  { type: 'AppSettings', label: '应用设置', capability: 'config.pull.appsettings' },
  { type: 'Profile', label: '档案', capability: 'config.pull.profile' },
  { type: 'CurrentComponent', label: '组件配置', capability: 'config.pull.components' },
  { type: 'CurrentAutomation', label: '自动化', capability: 'config.pull.automation' },
  { type: 'Logs', label: '日志', capability: 'config.pull.logs' },
  { type: 'PluginList', label: '插件列表', capability: 'config.pull.pluginlist' },
]

export function typeLabel(type: string) {
  return snapshotTypes.find((t) => t.type === type)?.label ?? type
}

export type PullStatus = 'Saved' | 'Offline' | 'Unsupported' | 'Timeout'

export const pullStatusLabels: Record<PullStatus, string> = {
  Saved: '已保存',
  Offline: '客户端不在线',
  Unsupported: '客户端不支持',
  Timeout: '客户端没有响应',
}

export interface Snapshot {
  id: string
  clientId: string
  type: SnapshotType
  length: number
  createdAt: string
  createdBy: string | null
}

export interface SnapshotDetail extends Snapshot {
  content: string
}

export interface PullResult {
  type: SnapshotType
  status: PullStatus
  snapshot: Snapshot | null
}

const base = '/api/v1/classisland/diagnostics'

export const diagnosticsApi = {
  pull: (clientId: string, types: SnapshotType[]) =>
    request<PullResult[]>(`${base}/clients/${clientId}/snapshots`, { method: 'POST', body: { types } }),
  list: (clientId: string) => request<Snapshot[]>(`${base}/clients/${clientId}/snapshots`),
  get: (id: string) => request<SnapshotDetail>(`${base}/snapshots/${id}`),
  remove: (id: string) => request<void>(`${base}/snapshots/${id}`, { method: 'DELETE' }),
}

export function formatSize(chars: number) {
  return chars < 1024 ? `${chars} 字符` : chars < 1024 * 1024 ? `${(chars / 1024).toFixed(1)} K` : `${(chars / 1048576).toFixed(1)} M`
}

/**
 * 把 JSON 内容格式化为便于阅读和对比的文本；不是 JSON 时原样返回。
 */
export function prettyContent(content: string) {
  try {
    return JSON.stringify(JSON.parse(content), null, 2)
  } catch {
    return content
  }
}

export interface LogEntry {
  time: string
  level: number
  category: string
  message: string
  exception: string | null
}

const levelNames = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical', 'None']

export function levelName(level: number) {
  return levelNames[level] ?? String(level)
}

/**
 * 解析客户端上传的日志。客户端序列化的是日志列表对象，条目可能在顶层数组或 `Items` 中。
 */
export function parseLogs(content: string): LogEntry[] | null {
  let data: unknown
  try {
    data = JSON.parse(content)
  } catch {
    return null
  }

  const items = Array.isArray(data)
    ? data
    : data && typeof data === 'object' && Array.isArray((data as { Items?: unknown }).Items)
      ? (data as { Items: unknown[] }).Items
      : null
  if (!items) {
    return null
  }

  return items.map((raw) => {
    const e = (raw ?? {}) as Record<string, unknown>
    const ex = e.Exception as Record<string, unknown> | null | undefined
    return {
      time: typeof e.Time === 'string' ? e.Time : '',
      level: typeof e.LogLevel === 'number' ? e.LogLevel : 2,
      category: typeof e.CategoryName === 'string' ? e.CategoryName : '',
      message: typeof e.Message === 'string' ? e.Message : '',
      exception: ex ? [ex.Message, ex.StackTrace].filter((x) => typeof x === 'string' && x).join('\n') : null,
    }
  })
}
