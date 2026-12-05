import { request } from 'aglaea-web-sdk'

/**
 * ClassIsland 核心插件的权限点。
 */
export const CorePermissions = {
  ConfigRead: 'classisland.config.read',
  ConfigWrite: 'classisland.config.write',
  SettingsManage: 'classisland.settings.manage',
} as const

export type ConfigKind =
  | 'Subject'
  | 'TimeLayout'
  | 'ClassPlan'
  | 'ClassPlanGroup'
  | 'Policy'
  | 'Credential'
  | 'DefaultSettings'
  | 'Components'

export type ConfigTargetType = 'OrgNode' | 'Client'

/**
 * 配置内容：ClassIsland 模型的 JSON（属性名为 PascalCase）。
 */
export type ConfigContent = Record<string, unknown>

export interface ConfigObjectSummary {
  id: string
  kind: ConfigKind
  key: string
  name: string
  updatedAt: string
  /**
   * 只在列表接口指定 includeContent 时返回。
   */
  content?: ConfigContent | null
}

export interface ConfigAssignment {
  id: string
  objectId: string
  targetType: ConfigTargetType
  targetId: string
  createdAt: string
}

export interface ConfigObject extends Omit<ConfigObjectSummary, 'content'> {
  content: ConfigContent
  createdAt: string
  assignments: ConfigAssignment[]
}

export interface TargetAssignment {
  assignment: ConfigAssignment
  object: ConfigObjectSummary
}

export interface EffectiveSource {
  source: string
  version: number
  content: unknown
}

export interface ClientInfo {
  id: string
  cuid: string
  orgNodeId: string
  displayName: string | null
  computerName: string | null
  isOnline: boolean
  approvalState: 'Pending' | 'Approved' | 'Rejected'
}

const base = '/api/v1/classisland'

export const configApi = {
  list: (kind?: ConfigKind, includeContent = false) =>
    request<ConfigObjectSummary[]>(`${base}/objects`, { query: { kind, includeContent: includeContent || undefined } }),
  get: (id: string) => request<ConfigObject>(`${base}/objects/${id}`),
  create: (kind: ConfigKind, name: string, content: ConfigContent, key?: string) =>
    request<ConfigObject>(`${base}/objects`, { method: 'POST', body: { kind, name, content, key } }),
  update: (id: string, name: string, content: ConfigContent) =>
    request<ConfigObject>(`${base}/objects/${id}`, { method: 'PUT', body: { name, content } }),
  remove: (id: string) => request<void>(`${base}/objects/${id}`, { method: 'DELETE' }),
  assign: (id: string, targetType: ConfigTargetType, targetId: string) =>
    request<ConfigAssignment>(`${base}/objects/${id}/assignments`, {
      method: 'POST',
      body: { targetType, targetId },
    }),
  unassign: (assignmentId: string) => request<void>(`${base}/assignments/${assignmentId}`, { method: 'DELETE' }),
  nodeAssignments: (orgNodeId: string) => request<TargetAssignment[]>(`${base}/org-nodes/${orgNodeId}/assignments`),
  clientAssignments: (clientId: string) => request<TargetAssignment[]>(`${base}/clients/${clientId}/assignments`),
  effective: (clientId: string) => request<EffectiveSource[]>(`${base}/clients/${clientId}/effective`),
}

export const clientApi = {
  search: (search: string, limit = 20) =>
    request<{ items: ClientInfo[], total: number }>('/api/v1/clients', {
      query: { search: search || undefined, approvalState: 'Approved', limit },
    }),
  get: (id: string) => request<ClientInfo>(`/api/v1/clients/${id}`),
}

/**
 * 客户端的显示名称。
 */
export function clientLabel(client: Pick<ClientInfo, 'displayName' | 'computerName' | 'cuid'>) {
  return client.displayName || client.computerName || client.cuid
}

/**
 * 新的 GUID（ClassIsland 中各项的 ID）。
 */
export function newGuid() {
  return crypto.randomUUID ? crypto.randomUUID() : fallbackGuid()
}

function fallbackGuid() {
  // 非安全上下文（HTTP 局域网访问）中没有 crypto.randomUUID。
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = (bytes[6]! & 0x0f) | 0x40
  bytes[8] = (bytes[8]! & 0x3f) | 0x80
  const hex = [...bytes].map((b) => b.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

/**
 * 深拷贝 JSON 数据。与 structuredClone 不同，可以用于 Vue 的响应式对象。
 */
export function cloneJson<T>(value: T): T {
  return JSON.parse(JSON.stringify(value)) as T
}
