import { definePlugin } from 'aglaea-web-sdk'
import { CorePermissions } from 'aglaea-classisland-web'

export default definePlugin({
  routes: [
    { path: '', component: () => import('./SettingsPage.vue'), title: '默认设置', permission: CorePermissions.ConfigRead },
  ],
  menus: [
    { label: '默认设置', to: '', permission: CorePermissions.ConfigRead, order: 22 },
  ],
})
