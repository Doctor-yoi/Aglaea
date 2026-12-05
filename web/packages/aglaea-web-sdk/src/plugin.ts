import type { Component } from 'vue'

import type { CapabilityRequirement } from './capabilities'
import type { JsonSchema } from './schema'

/**
 * 访问要求。`permission` 为数组时满足其中任一即可；`global` 为 true 时要求授予在根节点上。
 */
export interface AccessRequirement {
  permission?: string | readonly string[]
  global?: boolean
}

/**
 * 插件页面。挂载在 `/plugins/<插件 ID>/<path>` 下，并显示在控制台布局中。
 */
export interface PluginRoute extends AccessRequirement {
  /**
   * 相对路径，如 `''`、`'devices'`、`'devices/:id'`。
   */
  path: string
  /**
   * 页面组件，可以是异步组件 `() => import('./Page.vue')`。
   */
  component: Component | (() => Promise<unknown>)
  /**
   * 浏览器标签页标题。
   */
  title?: string
}

/**
 * 侧栏菜单项，显示在“插件”分组中。
 */
export interface PluginMenu extends AccessRequirement {
  label: string
  /**
   * 相对于插件根路径的路径，如 `''` 或 `'devices'`。
   */
  to: string
  icon?: Component
  /**
   * 排序，越小越靠前。
   */
  order?: number
}

export interface ClientActionResult {
  failed?: { clientId: string, message: string }[]
}

/**
 * 客户端操作执行前要填写的表单，由外壳按 JSON Schema 渲染，填写的值传给 {@link ClientAction.run}。
 */
export interface ClientActionForm {
  schema: JsonSchema
  /**
   * 每次打开时的初始值，缺省时使用 schema 中的默认值。
   */
  initial?: () => Record<string, unknown>
}

/**
 * 对客户端执行的操作。显示在客户端详情页；`batch` 为 true 时也显示在客户端列表的批量操作中。
 */
export interface ClientAction {
  /**
   * 唯一 ID，建议以插件 ID 为前缀。
   */
  id: string
  label: string
  icon?: Component
  /**
   * 需要的客户端能力。能力不足的客户端上禁用此操作，批量执行时跳过并列出原因。
   */
  requires?: CapabilityRequirement
  /**
   * 需要在客户端所属节点上拥有的权限点。
   */
  permission?: string
  batch?: boolean
  /**
   * 执行前要填写的表单。提供时外壳先显示表单，确认后再执行。
   */
  form?: ClientActionForm
  /**
   * 执行操作。`input` 为表单填写的值（未提供表单时为 undefined）。返回失败的客户端及原因；抛出异常视为全部失败。
   */
  run: (clientIds: string[], input?: Record<string, unknown>) => Promise<ClientActionResult | void>
  /**
   * 来源插件 ID，由外壳填写。
   */
  source?: string
}

/**
 * 设置页面中的一节。提供 `schema` 时由外壳按 JSON Schema 渲染表单并调用 `load`、`save`；
 * 也可以提供自定义组件。
 */
export interface SettingsSection extends AccessRequirement {
  id: string
  title: string
  component?: Component
  schema?: JsonSchema
  load?: () => Promise<Record<string, unknown>>
  save?: (value: Record<string, unknown>) => Promise<unknown>
}

export interface PluginContext {
  id: string
  name: string
  version: string
  /**
   * 插件页面的根路径，如 `/plugins/my.plugin`。
   */
  basePath: string
}

/**
 * 插件前端入口模块的默认导出。
 */
export interface AglaeaWebPlugin {
  routes?: PluginRoute[]
  menus?: PluginMenu[]
  clientActions?: ClientAction[]
  /**
   * 插件新增的客户端能力的显示名称，如 `{ 'my.plugin.lock': '锁屏' }`。
   */
  capabilityLabels?: Record<string, string>
  settings?: SettingsSection[]
  /**
   * 插件加载后调用一次。
   */
  setup?: (context: PluginContext) => void | Promise<void>
}

/**
 * 定义插件前端。只用于获得类型检查，原样返回参数。
 *
 * ```ts
 * export default definePlugin({
 *   routes: [{ path: '', component: () => import('./Home.vue'), title: '考勤' }],
 *   menus: [{ label: '考勤', to: '', permission: 'attendance.read' }],
 * })
 * ```
 */
export function definePlugin(plugin: AglaeaWebPlugin): AglaeaWebPlugin {
  return plugin
}
