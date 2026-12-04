import type { AccessTokenResponse } from '@/api/components'

/**
 * 保存在浏览器中的登录会话。
 */
export interface StoredSession {
  accessToken: string
  refreshToken: string
  /**
   * 访问令牌的过期时间（毫秒时间戳）。
   */
  expiresAt: number
}

export type SessionEndReason = 'logout' | 'expired'

const storageKey = 'aglaea-session'

/**
 * 距离过期不足此时长时，在发送请求前先刷新访问令牌。
 */
const refreshLeewayMs = 60_000

function readStoredSession(): StoredSession | null {
  try {
    const raw = window.localStorage.getItem(storageKey)
    if (!raw) {
      return null
    }

    const value = JSON.parse(raw) as Partial<StoredSession>
    return typeof value.accessToken === 'string' && typeof value.refreshToken === 'string'
      && typeof value.expiresAt === 'number'
      ? value as StoredSession
      : null
  } catch {
    return null
  }
}

const current = shallowRef<StoredSession | null>(readStoredSession())
const endListeners = new Set<(reason: SessionEndReason) => void>()
let refreshing: Promise<boolean> | null = null

/**
 * 当前会话（只读）。
 */
export const session = readonly(current)

export function hasSession() {
  return current.value != null
}

/**
 * 保存登录、初始化、刷新或修改密码后签发的令牌。
 */
export function saveSession(response: AccessTokenResponse) {
  const value: StoredSession = {
    accessToken: response.accessToken,
    refreshToken: response.refreshToken,
    expiresAt: Date.now() + Number(response.expiresIn) * 1000,
  }
  current.value = value
  window.localStorage.setItem(storageKey, JSON.stringify(value))
}

/**
 * 清除会话并通知订阅者（例如跳转到登录页）。
 */
export function endSession(reason: SessionEndReason) {
  if (!current.value) {
    return
  }

  current.value = null
  window.localStorage.removeItem(storageKey)
  endListeners.forEach((listener) => listener(reason))
}

/**
 * 订阅会话结束事件。
 */
export function onSessionEnd(listener: (reason: SessionEndReason) => void) {
  endListeners.add(listener)
  return () => endListeners.delete(listener)
}

/**
 * 使用刷新令牌换取新的访问令牌。并发调用会共享同一次刷新。
 * @returns 是否刷新成功。刷新令牌无效时结束会话并返回 false；网络错误时抛出异常，不结束会话。
 */
export function refreshSession(): Promise<boolean> {
  const snapshot = current.value
  if (!snapshot) {
    return Promise.resolve(false)
  }

  refreshing ??= (async () => {
    try {
      const response = await fetch(`${import.meta.env.VITE_API_BASE_URL ?? ''}/api/v1/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: snapshot.refreshToken }),
      })
      if (response.ok) {
        saveSession(await response.json() as AccessTokenResponse)
        return true
      }

      // 其它标签页可能已经刷新过令牌，旧的刷新令牌随之失效。
      if (current.value && current.value.refreshToken !== snapshot.refreshToken) {
        return true
      }

      if (response.status === 401 || response.status === 400) {
        endSession('expired')
        return false
      }

      throw new Error(`刷新令牌失败：${response.status}`)
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

/**
 * 获取可用的访问令牌，快过期时先刷新。没有会话时返回 null。
 */
export async function getAccessToken(): Promise<string | null> {
  const value = current.value
  if (!value) {
    return null
  }

  if (value.expiresAt - Date.now() < refreshLeewayMs) {
    try {
      if (!await refreshSession()) {
        return null
      }
    } catch {
      // 网络暂时不可用时仍然使用旧令牌，由服务器决定是否有效。
    }
  }

  return current.value?.accessToken ?? null
}

// 多个标签页共享同一个会话：其它标签页刷新或退出时同步状态。
window.addEventListener('storage', (event) => {
  if (event.key !== storageKey) {
    return
  }

  const value = readStoredSession()
  if (value) {
    current.value = value
  } else if (current.value) {
    current.value = null
    endListeners.forEach((listener) => listener('logout'))
  }
})

// 在访问令牌过期前主动刷新，保持实时连接等长期使用令牌的功能可用。
let refreshTimer: ReturnType<typeof setTimeout> | undefined
watch(current, (value) => {
  clearTimeout(refreshTimer)
  if (!value) {
    return
  }

  const delay = Math.max(value.expiresAt - Date.now() - refreshLeewayMs * 2, 5_000)
  refreshTimer = setTimeout(() => {
    void refreshSession().catch(() => undefined)
  }, delay)
}, { immediate: true })
