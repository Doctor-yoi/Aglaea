import type { AglaeaHost } from 'aglaea-web-sdk'

import { useAccess } from '@/composables/useAccess'
import { capabilityLabel } from '@/composables/useCapabilities'
import { useAuthStore } from '@/stores/auth'
import { useOrgStore } from '@/stores/org'
import { useRealtimeStore } from '@/stores/realtime'
import router from '@/router'
import { getErrorMessage } from '@/utils/errors'
import { pluginRequest } from './request'

/**
 * 创建并注入插件 SDK 使用的宿主对象。必须在安装 pinia 之后、加载插件之前调用。
 */
export function installPluginHost() {
  const auth = useAuthStore()
  const org = useOrgStore()
  const realtime = useRealtimeStore()
  const access = useAccess()

  const host: AglaeaHost = {
    version: __APP_VERSION__,
    request: pluginRequest,
    getErrorMessage,
    currentUser: computed(() => auth.user
      ? { id: auth.user.id, userName: auth.user.userName, displayName: auth.user.displayName, isRoot: auth.user.isRoot }
      : null),
    orgNodes: computed(() => org.nodes.map((n) => ({
      id: n.id,
      parentId: n.parentId,
      name: n.name,
      kind: n.kind,
      accessible: n.accessible,
    }))),
    displayPath: (id) => org.displayPath(id),
    can: access.can,
    canGlobal: access.canGlobal,
    onRealtimeEvent: (type, handler) => realtime.on(type, handler),
    capabilityLabel,
    navigate: (to) => router.push(to).then(() => undefined),
  }

  globalThis.__AGLAEA_HOST__ = host
}
