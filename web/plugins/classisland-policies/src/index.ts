import { definePlugin } from 'aglaea-web-sdk'
import { CorePermissions } from 'aglaea-classisland-web'

export default definePlugin({
  routes: [
    { path: '', component: () => import('./PoliciesPage.vue'), title: '策略', permission: CorePermissions.ConfigRead },
    {
      path: 'credentials',
      component: () => import('./CredentialsPage.vue'),
      title: '凭据',
      permission: CorePermissions.ConfigRead,
    },
  ],
  menus: [
    { label: '策略', to: '', permission: CorePermissions.ConfigRead, order: 20 },
    { label: '凭据', to: 'credentials', permission: CorePermissions.ConfigRead, order: 21 },
  ],
})
