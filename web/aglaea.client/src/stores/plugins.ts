import type { NavItem } from '@/navigation'

/**
 * 插件前端扩展：插件注册的菜单与路由。
 */
export const usePluginStore = defineStore('plugins', () => {
  const menus = ref<NavItem[]>([])

  return { menus }
})
