import { definePlugin, getErrorMessage, type ClientActionResult } from 'aglaea-web-sdk'

import { defaultContent, deliveryStatusLabels, notificationApi, NotificationPermissions, notificationSchema,
  type NotificationContent } from './api'

const permission = NotificationPermissions.Send

export default definePlugin({
  routes: [
    { path: '', component: () => import('./SendPage.vue'), title: '发送通知', permission },
    { path: 'schedules', component: () => import('./SchedulesPage.vue'), title: '定时通知', permission },
    { path: 'records', component: () => import('./RecordsPage.vue'), title: '发送记录', permission },
  ],
  menus: [
    { label: '发送通知', to: '', permission, order: 30 },
    { label: '定时通知', to: 'schedules', permission, order: 31 },
    { label: '发送记录', to: 'records', permission, order: 32 },
  ],
  clientActions: [
    {
      id: 'aglaea.classisland.notifications.send',
      label: '发送通知',
      requires: 'notify',
      permission,
      batch: true,
      form: {
        schema: notificationSchema,
        initial: () => ({ ...defaultContent() }),
      },
      run: async (clientIds, input): Promise<ClientActionResult> => {
        const notification = { ...defaultContent(), ...input } as NotificationContent
        try {
          const record = await notificationApi.send(notification, { clientIds })
          return {
            failed: record.deliveries
              .filter((d) => d.status !== 'Sent')
              .map((d) => ({ clientId: d.clientId, message: deliveryStatusLabels[d.status] })),
          }
        } catch (error) {
          throw new Error(getErrorMessage(error))
        }
      },
    },
  ],
})
