import { definePlugin } from 'aglaea-web-sdk'

const permission = 'samples.hello.use'

export default definePlugin({
  routes: [{ path: '', component: () => import('./HelloPage.vue'), title: '示例插件', permission }],
  menus: [{ label: '示例插件', to: '', permission, order: 100 }],
  setup: (context) => {
    console.info(`[${context.id}] 示例插件前端已加载，版本 ${context.version}`)
  },
})
