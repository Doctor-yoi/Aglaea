import type { AccessTokenResponse, CurrentUser, MyAccessDto } from '@/api/components'
import { GetCurrentUser, GetMyAccess, Login, Logout } from '@/api/services/Auth'
import { GetSetupStatus, Setup } from '@/api/services/Setup'
import { ApiError } from '@/services/http'
import { endSession, hasSession, onSessionEnd, saveSession, session } from '@/services/session'

export interface LoginForm {
  userName: string
  password: string
  twoFactorCode?: string
  twoFactorRecoveryCode?: string
}

export interface SetupForm {
  setupToken: string
  userName: string
  password: string
  displayName?: string
}

/**
 * 只允许站内相对路径作为登录后的跳转目标。
 */
export function getSafeRedirect(value: unknown, fallback = '/') {
  const target = Array.isArray(value) ? value[0] : value
  return typeof target === 'string' && target.startsWith('/') && !target.startsWith('//')
    ? target
    : fallback
}

export const useAuthStore = defineStore('auth', () => {
  const user = ref<CurrentUser | null>(null)
  const access = ref<MyAccessDto | null>(null)
  const initialized = ref<boolean | null>(null)
  const sessionEndReason = ref<'logout' | 'expired' | null>(null)
  let loading: Promise<void> | null = null

  const isAuthenticated = computed(() => session.value != null && user.value != null)

  onSessionEnd((reason) => {
    user.value = null
    access.value = null
    sessionEndReason.value = reason
  })

  /**
   * 查询服务器是否已经初始化。结果在初始化后缓存。
   */
  async function checkInitialized(force = false) {
    if (initialized.value === true && !force) {
      return true
    }

    const status = await GetSetupStatus({ meta: { anonymous: true } })
    initialized.value = status.isInitialized
    return status.isInitialized
  }

  /**
   * 加载当前用户与权限。已加载时直接返回。
   */
  function ensureLoaded(force = false): Promise<void> {
    if (!hasSession()) {
      return Promise.resolve()
    }

    if (user.value && access.value && !force) {
      return Promise.resolve()
    }

    loading ??= (async () => {
      try {
        const [me, myAccess] = await Promise.all([GetCurrentUser(), GetMyAccess()])
        user.value = me
        access.value = myAccess
      } finally {
        loading = null
      }
    })()
    return loading
  }

  async function acceptTokens(tokens: AccessTokenResponse) {
    saveSession(tokens)
    sessionEndReason.value = null
    user.value = null
    access.value = null
    await ensureLoaded()
  }

  /**
   * 登录。需要两步验证时抛出代码为 `requires_two_factor` 的 {@link ApiError}。
   */
  async function login(form: LoginForm) {
    const tokens = await Login({
      data: {
        userName: form.userName.trim(),
        password: form.password,
        twoFactorCode: form.twoFactorCode?.trim() || null,
        twoFactorRecoveryCode: form.twoFactorRecoveryCode?.trim() || null,
      },
      meta: { anonymous: true },
    })
    await acceptTokens(tokens)
  }

  /**
   * 首次启动初始化：创建 root 用户并登录。
   */
  async function setup(form: SetupForm) {
    const tokens = await Setup({
      data: {
        setupToken: form.setupToken.trim(),
        userName: form.userName.trim(),
        password: form.password,
        displayName: form.displayName?.trim() || null,
      },
      meta: { anonymous: true },
    })
    initialized.value = true
    await acceptTokens(tokens)
  }

  /**
   * 退出登录。
   * @param everywhere 是否使所有设备上的令牌失效。
   */
  async function logout(everywhere = false) {
    if (everywhere) {
      try {
        await Logout()
      } catch (error) {
        if (!(error instanceof ApiError) || error.status !== 401) {
          throw error
        }
      }
    }

    endSession('logout')
  }

  return {
    user,
    access,
    initialized,
    sessionEndReason,
    isAuthenticated,
    checkInitialized,
    ensureLoaded,
    acceptTokens,
    login,
    setup,
    logout,
  }
})
