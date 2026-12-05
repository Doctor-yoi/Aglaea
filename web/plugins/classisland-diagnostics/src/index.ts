import { definePlugin, navigate } from 'aglaea-web-sdk'

import { DiagnosticsPermissions } from './api'

const basePath = '/plugins/aglaea.classisland.diagnostics'

export default definePlugin({
  routes: [
    { path: '', component: () => import('./DiagnosticsPage.vue'), title: '客户端诊断', permission: DiagnosticsPermissions.Pull },
  ],
  menus: [
    { label: '客户端诊断', to: '', permission: DiagnosticsPermissions.Pull, order: 41 },
  ],
  clientActions: [
    {
      id: 'aglaea.classisland.diagnostics.open',
      label: '诊断',
      permission: DiagnosticsPermissions.Pull,
      run: async (clientIds) => {
        await navigate(`${basePath}?clientId=${encodeURIComponent(clientIds[0] ?? '')}`)
      },
    },
  ],
})
