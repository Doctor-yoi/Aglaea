import { onScopeDispose, type Ref } from 'vue'

export interface CurrentUser {
  id: string
  userName: string
  displayName: string
  isRoot: boolean
}

export interface OrgNode {
  id: string
  parentId: string | null
  name: string
  kind: string
  /**
   * 当前用户在此节点上有授权。为 false 的节点只是为了显示路径而返回的祖先节点。
   */
  accessible: boolean
}

export interface RealtimeEvent<T = unknown> {
  type: string
  data: T
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  /**
   * 查询参数，值为 null 或 undefined 的项被忽略。
   */
  query?: Record<string, string | number | boolean | null | undefined>
  /**
   * 请求体。普通对象按 JSON 发送，FormData 与 Blob 原样发送。
   */
  body?: unknown
  headers?: Record<string, string>
  signal?: AbortSignal
}

/**
 * 请求失败。`problem` 为服务器返回的 ProblemDetails。
 */
export interface RequestError extends Error {
  status: number
  code?: string
  problem: Record<string, unknown>
}

/**
 * Web 外壳提供给插件的能力。插件不直接使用它，而是调用本包导出的函数。
 */
export interface AglaeaHost {
  version: string
  request<T = unknown>(path: string, options?: RequestOptions): Promise<T>
  getErrorMessage(error: unknown, fallback?: string): string
  currentUser: Readonly<Ref<CurrentUser | null>>
  orgNodes: Readonly<Ref<readonly OrgNode[]>>
  displayPath(orgNodeId: string): string
  can(permission: string, orgNodeId?: string | null): boolean
  canGlobal(permission: string): boolean
  onRealtimeEvent<T = unknown>(type: string, handler: (event: RealtimeEvent<T>) => void): () => void
  capabilityLabel(capability: string): string
  /**
   * 在控制台内跳转到指定路径，如 `/plugins/my.plugin/devices?id=1`。
   */
  navigate(to: string): Promise<void>
}

declare global {
  var __AGLAEA_HOST__: AglaeaHost | undefined
}

/**
 * 获取 Web 外壳。只能在外壳加载插件之后调用（插件模块的顶层代码执行时外壳已经就绪）。
 */
export function getHost(): AglaeaHost {
  const host = globalThis.__AGLAEA_HOST__
  if (!host) {
    throw new Error('aglaea-web-sdk 只能在 Aglaea Web 外壳中使用。')
  }

  return host
}

/**
 * 调用服务器 API，自动附加当前用户的访问令牌，令牌过期时自动刷新。
 *
 * ```ts
 * const items = await request<Item[]>('/api/my-plugin/items', { query: { orgNodeId } })
 * await request('/api/my-plugin/items', { method: 'POST', body: { name } })
 * ```
 *
 * 失败时抛出 {@link RequestError}，可以用 {@link getErrorMessage} 转换为提示文字。
 */
export function request<T = unknown>(path: string, options?: RequestOptions): Promise<T> {
  return getHost().request<T>(path, options)
}

/**
 * 把请求错误转换为可以展示给用户的中文说明。
 */
export function getErrorMessage(error: unknown, fallback?: string) {
  return getHost().getErrorMessage(error, fallback)
}

/**
 * 当前登录的用户。
 */
export function useCurrentUser() {
  return getHost().currentUser
}

/**
 * 按当前用户的授权判断是否显示功能。服务器仍会校验每个请求。
 */
export function useAccess() {
  const host = getHost()
  return {
    /**
     * 是否在节点上拥有权限（授权对子树生效）。未指定节点时判断是否在任一节点上拥有。
     */
    can: (permission: string, orgNodeId?: string | null) => host.can(permission, orgNodeId),
    /**
     * 是否拥有全局权限（授予在根节点上）。
     */
    canGlobal: (permission: string) => host.canGlobal(permission),
  }
}

/**
 * 当前用户可见的组织节点。
 */
export function useOrg() {
  const host = getHost()
  return {
    nodes: host.orgNodes,
    displayPath: (orgNodeId: string) => host.displayPath(orgNodeId),
  }
}

/**
 * 在当前组件或作用域存活期间订阅实时事件。`type` 为 `*` 时接收全部事件。
 *
 * 内核推送客户端事件 `clients.online`、`clients.offline`、`clients.registered` 等；插件通过服务端 SDK 推送的事件
 * 类型以插件 ID 为前缀。
 */
export function useRealtimeEvent<T = unknown>(type: string, handler: (event: RealtimeEvent<T>) => void) {
  const off = getHost().onRealtimeEvent<T>(type, handler)
  onScopeDispose(off)
  return off
}

/**
 * 客户端能力的显示名称。
 */
export function capabilityLabel(capability: string) {
  return getHost().capabilityLabel(capability)
}

/**
 * 在控制台内跳转。可在客户端操作的 `run` 等组件之外的代码中使用；组件内也可以直接用 vue-router。
 */
export function navigate(to: string) {
  return getHost().navigate(to)
}
