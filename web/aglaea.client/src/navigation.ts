import type { Component } from 'vue'
import type { RouteLocationRaw, RouteMeta } from 'vue-router'
import {
  DesktopOutline,
  DocumentTextOutline,
  ExtensionPuzzleOutline,
  GitNetworkOutline,
  HomeOutline,
  PeopleOutline,
  SettingsOutline,
  ShieldCheckmarkOutline,
} from '@vicons/ionicons5'

import { useAccess } from '@/composables/useAccess'

/**
 * 侧边菜单项。
 */
export interface NavItem {
  key: string
  label: string
  icon?: Component
  to: RouteLocationRaw
  /**
   * 拥有其中任一权限点即显示。
   */
  permission?: string | string[]
  global?: boolean
  /**
   * 菜单分组。
   */
  group?: 'main' | 'system' | 'plugins'
  order?: number
}

export const coreNavItems: NavItem[] = [
  { key: 'home', label: '概览', icon: HomeOutline, to: { name: 'home' }, group: 'main', order: 0 },
  {
    key: 'org',
    label: '组织架构',
    icon: GitNetworkOutline,
    to: { name: 'org' },
    permission: ['org.manage', 'enrollment.manage', 'clients.read', 'roles.assign'],
    group: 'main',
    order: 10,
  },
  {
    key: 'clients',
    label: '客户端',
    icon: DesktopOutline,
    to: { name: 'clients' },
    permission: 'clients.read',
    group: 'main',
    order: 20,
  },
  {
    key: 'users',
    label: '用户',
    icon: PeopleOutline,
    to: { name: 'users' },
    permission: ['users.manage', 'roles.assign'],
    group: 'system',
    order: 10,
  },
  {
    key: 'roles',
    label: '角色',
    icon: ShieldCheckmarkOutline,
    to: { name: 'roles' },
    permission: ['roles.manage', 'roles.assign'],
    group: 'system',
    order: 20,
  },
  {
    key: 'plugins',
    label: '插件',
    icon: ExtensionPuzzleOutline,
    to: { name: 'plugins' },
    permission: 'plugins.manage',
    global: true,
    group: 'system',
    order: 30,
  },
  {
    key: 'operation-logs',
    label: '操作日志',
    icon: DocumentTextOutline,
    to: { name: 'operation-logs' },
    permission: 'logs.read',
    global: true,
    group: 'system',
    order: 40,
  },
  { key: 'settings', label: '设置', icon: SettingsOutline, to: { name: 'settings' }, group: 'system', order: 50 },
]

/**
 * 判断当前用户是否满足权限要求（拥有其中任一权限点）。
 */
export function usePermissionCheck() {
  const access = useAccess()
  return (requirement: Pick<RouteMeta, 'permission' | 'global'>) => {
    if (!requirement.permission) {
      return true
    }

    const permissions = Array.isArray(requirement.permission) ? requirement.permission : [requirement.permission]
    return permissions.some((p) => requirement.global ? access.canGlobal(p) : access.can(p))
  }
}
