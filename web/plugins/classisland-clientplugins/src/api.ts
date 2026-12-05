import { request } from 'aglaea-web-sdk'

/**
 * 客户端插件管理插件的权限点。
 */
export const ClientPluginPermissions = {
  Read: 'classisland.clientplugins.read',
  Manage: 'classisland.clientplugins.manage',
} as const

export interface ClientPluginPackage {
  pluginId: string
  name: string
  version: string
  description: string | null
  size: number
  sha256: string
  minClientVersion: string | null
  sourcePluginId: string
  sourcePluginName: string
}

export type ClientPluginTargetType = 'OrgNode' | 'Client'

export interface ClientPluginAssignment {
  id: string
  pluginId: string
  pluginName: string | null
  targetType: ClientPluginTargetType
  targetId: string
  targetName: string | null
  inherited: boolean
  createdAt: string
}

export type ClientPluginInstallState =
  | 'Unsupported'
  | 'Sent'
  | 'WaitingConfirmation'
  | 'PendingRestart'
  | 'Installed'
  | 'Declined'
  | 'VerificationFailed'
  | 'Failed'
  | 'Uninstalling'
  | 'RemovedByClient'

export interface ClientPluginInstallation {
  clientId: string
  clientName: string | null
  isOnline: boolean
  pluginId: string
  version: string
  state: ClientPluginInstallState
  message: string | null
  updatedAt: string
}

const base = '/api/v1/classisland/client-plugins'

export const clientPluginApi = {
  packages: () => request<ClientPluginPackage[]>(`${base}/packages`),
  assignments: (query: { orgNodeId?: string, clientId?: string } = {}) =>
    request<ClientPluginAssignment[]>(`${base}/assignments`, { query }),
  assign: (pluginId: string, targetType: ClientPluginTargetType, targetId: string) =>
    request<ClientPluginAssignment>(`${base}/assignments`, { method: 'POST', body: { pluginId, targetType, targetId } }),
  unassign: (id: string) => request<void>(`${base}/assignments/${id}`, { method: 'DELETE' }),
  installations: (query: { clientId?: string, pluginId?: string } = {}) =>
    request<ClientPluginInstallation[]>(`${base}/installations`, { query }),
  sync: (clientId: string) => request<void>(`${base}/clients/${clientId}/sync`, { method: 'POST' }),
}

export const installStateLabels: Record<ClientPluginInstallState, string> = {
  Unsupported: '不支持',
  Sent: '已发送',
  WaitingConfirmation: '等待本机确认',
  PendingRestart: '等待重启',
  Installed: '已安装',
  Declined: '本机已拒绝',
  VerificationFailed: '校验失败',
  Failed: '安装失败',
  Uninstalling: '正在卸载',
  RemovedByClient: '客户端已卸载',
}

export const installStateTypes: Record<ClientPluginInstallState, 'default' | 'info' | 'success' | 'warning' | 'error'> = {
  Unsupported: 'default',
  Sent: 'info',
  WaitingConfirmation: 'warning',
  PendingRestart: 'info',
  Installed: 'success',
  Declined: 'warning',
  VerificationFailed: 'error',
  Failed: 'error',
  Uninstalling: 'info',
  RemovedByClient: 'warning',
}

export function formatSize(bytes: number) {
  if (bytes < 1024) {
    return `${bytes} B`
  }
  if (bytes < 1024 * 1024) {
    return `${(bytes / 1024).toFixed(1)} KB`
  }
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`
}
