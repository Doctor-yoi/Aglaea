import { definePlugin } from 'aglaea-web-sdk'

import { AuditPermissions } from './api'

export default definePlugin({
  routes: [
    { path: '', component: () => import('./AuditPage.vue'), title: '客户端审计', permission: AuditPermissions.Read },
  ],
  menus: [
    { label: '客户端审计', to: '', permission: AuditPermissions.Read, order: 40 },
  ],
})
