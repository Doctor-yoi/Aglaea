import { useAuthStore } from '@/stores/auth'
import { useOrgStore } from '@/stores/org'

/**
 * 内核权限点。
 */
export const Permissions = {
  OrgManage: 'org.manage',
  EnrollmentManage: 'enrollment.manage',
  RolesAssign: 'roles.assign',
  RolesManage: 'roles.manage',
  UsersManage: 'users.manage',
  PluginsManage: 'plugins.manage',
  ClientsRead: 'clients.read',
  ClientsManage: 'clients.manage',
  LogsRead: 'logs.read',
} as const

/**
 * 按当前用户的授权判断是否显示菜单与按钮。服务器仍会校验每个请求，这里只用于改善界面。
 *
 * 每项授权对节点的整个子树生效；授予在根节点上的权限即为全局权限。
 */
export function useAccess() {
  const auth = useAuthStore()
  const org = useOrgStore()

  const isRoot = computed(() => auth.access?.isRoot ?? false)
  const grants = computed(() => auth.access?.grants ?? [])

  function grantAllows(permissions: readonly string[], permission: string) {
    return permissions.includes('*') || permissions.includes(permission)
  }

  /**
   * 是否在指定节点上拥有权限。未指定节点时判断是否在任一节点上拥有该权限。
   */
  function can(permission: string, orgNodeId?: string | null): boolean {
    if (isRoot.value) {
      return true
    }

    const relevant = grants.value.filter((g) => grantAllows(g.permissions, permission))
    if (orgNodeId === undefined) {
      return relevant.length > 0
    }

    if (!orgNodeId) {
      return false
    }

    const ancestors = new Set(org.pathOf(orgNodeId).map((n) => n.id))
    return relevant.some((g) => ancestors.has(g.orgNodeId))
  }

  /**
   * 是否拥有全局权限（授予在根节点上）。
   */
  function canGlobal(permission: string) {
    if (isRoot.value) {
      return true
    }

    // 有任何授权的用户都能看到根节点（作为祖先节点返回）。
    return grants.value.some((g) => grantAllows(g.permissions, permission) && g.orgNodeId === org.rootId)
  }

  return { isRoot, grants, can, canGlobal }
}
