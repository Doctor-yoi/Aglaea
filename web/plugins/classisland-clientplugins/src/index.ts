import { definePlugin, getErrorMessage, type ClientActionResult } from 'aglaea-web-sdk'

import { clientPluginApi, ClientPluginPermissions } from './api'

export default definePlugin({
  routes: [
    { path: '', component: () => import('./PackagesPage.vue'), title: '客户端插件',
      permission: ClientPluginPermissions.Read },
    { path: 'installations', component: () => import('./InstallationsPage.vue'), title: '插件安装状态',
      permission: ClientPluginPermissions.Read },
  ],
  menus: [
    { label: '客户端插件', to: '', permission: ClientPluginPermissions.Read, order: 50 },
    { label: '插件安装状态', to: 'installations', permission: ClientPluginPermissions.Read, order: 51 },
  ],
  capabilityLabels: {
    'plugin.install': '由集控安装插件',
  },
  clientActions: [
    {
      id: 'aglaea.classisland.clientplugins.sync',
      label: '重新推送客户端插件',
      requires: 'plugin.install',
      permission: ClientPluginPermissions.Manage,
      batch: true,
      run: async (clientIds): Promise<ClientActionResult> => {
        const failed: { clientId: string, message: string }[] = []
        for (const clientId of clientIds) {
          try {
            await clientPluginApi.sync(clientId)
          } catch (error) {
            failed.push({ clientId, message: getErrorMessage(error) })
          }
        }
        return { failed }
      },
    },
  ],
})
