import { definePlugin } from 'aglaea-web-sdk'
import { CorePermissions } from 'aglaea-classisland-web'

const permission = CorePermissions.ConfigRead

export default definePlugin({
  routes: [
    { path: '', component: () => import('./ClassPlansPage.vue'), title: '课表', permission },
    { path: 'time-layouts', component: () => import('./TimeLayoutsPage.vue'), title: '时间表', permission },
    { path: 'subjects', component: () => import('./SubjectsPage.vue'), title: '科目', permission },
    { path: 'groups', component: () => import('./ClassPlanGroupsPage.vue'), title: '课表群', permission },
    {
      path: 'import',
      component: () => import('./ImportPage.vue'),
      title: '表格导入',
      permission: CorePermissions.ConfigWrite,
      global: true,
    },
  ],
  menus: [
    { label: '课表', to: '', permission, order: 10 },
    { label: '时间表', to: 'time-layouts', permission, order: 11 },
    { label: '科目', to: 'subjects', permission, order: 12 },
    { label: '课表群', to: 'groups', permission, order: 13 },
    { label: '表格导入', to: 'import', permission: CorePermissions.ConfigWrite, global: true, order: 14 },
  ],
})
