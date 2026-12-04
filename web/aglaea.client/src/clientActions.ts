import type { Component } from 'vue'

import type { CapabilityRequirement } from '@/composables/useCapabilities'

/**
 * 对单个或多个客户端执行的操作（通常由插件提供）。
 */
export interface ClientAction {
  /**
   * 唯一 ID，建议以插件 ID 为前缀。
   */
  id: string
  label: string
  icon?: Component
  /**
   * 需要的客户端能力。能力不足的客户端上禁用此操作，批量执行时跳过。
   */
  requires?: CapabilityRequirement
  /**
   * 需要在客户端所属节点上拥有的权限点。
   */
  permission?: string
  /**
   * 是否可以批量执行。
   */
  batch?: boolean
  /**
   * 执行操作。返回失败的客户端及原因；抛出异常视为全部失败。
   */
  run: (clientIds: string[]) => Promise<ClientActionResult | void>
  /**
   * 来源插件 ID。
   */
  source?: string
}

export interface ClientActionResult {
  failed?: { clientId: string, message: string }[]
}

const actions = shallowRef<ClientAction[]>([])

/**
 * 当前注册的客户端操作。
 */
export const clientActions = computed(() => actions.value)

/**
 * 注册客户端操作，返回取消注册的函数。
 */
export function registerClientAction(action: ClientAction) {
  actions.value = [...actions.value.filter((a) => a.id !== action.id), action]
  return () => {
    actions.value = actions.value.filter((a) => a !== action)
  }
}
