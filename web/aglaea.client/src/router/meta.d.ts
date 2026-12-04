import 'vue-router'

export {}

declare module 'vue-router' {
  interface RouteMeta {
    title: string
    /**
     * 需要登录。
     */
    requiresAuth?: boolean
    /**
     * 访问页面需要的权限点。服务器仍会校验，这里只用于提前提示。
     */
    permission?: string | string[]
    /**
     * 权限点必须授予在根节点上（全局权限）。
     */
    global?: boolean
    /**
     * 由插件注册的页面所属的插件 ID。
     */
    pluginId?: string
  }
}
