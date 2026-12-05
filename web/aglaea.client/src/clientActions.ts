import type { ClientAction } from 'aglaea-web-sdk'

export type { ClientAction, ClientActionResult } from 'aglaea-web-sdk'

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
