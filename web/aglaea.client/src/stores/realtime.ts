import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'

import { getAccessToken, hasSession } from '@/services/session'

/**
 * 实时连接状态。`ready` 表示服务器已经登记连接，此后发生的事件都会推送过来。
 */
export type RealtimeState = 'idle' | 'connecting' | 'ready' | 'reconnecting' | 'disconnected'

/**
 * 服务器推送的事件。
 */
export interface RealtimeEvent<T = unknown> {
  type: string
  data: T
}

/**
 * 客户端事件的数据。
 */
export interface ClientRealtimeEventData {
  clientId: string
  cuid: string
  orgNodeId: string
  previousOrgNodeId: string | null
  mergedIntoClientId: string | null
}

type EventHandler = (event: RealtimeEvent) => void

const hubPath = `${import.meta.env.VITE_API_BASE_URL ?? ''}/api/v1/realtime`
const retryDelays = [0, 2_000, 5_000, 10_000, 20_000, 30_000]

export const useRealtimeStore = defineStore('realtime', () => {
  const state = ref<RealtimeState>('idle')
  /**
   * 每次收到 ready 时递增。页面据此在连接建立或重连后重新加载数据。
   */
  const readyEpoch = ref(0)
  const lastError = ref<string | null>(null)

  const handlers = new Map<string, Set<EventHandler>>()
  let connection: HubConnection | null = null
  let stopping = false
  let attempt = 0
  let retryTimer: ReturnType<typeof setTimeout> | undefined

  function dispatch(event: RealtimeEvent) {
    for (const key of [event.type, '*']) {
      handlers.get(key)?.forEach((handler) => {
        try {
          handler(event)
        } catch (error) {
          console.error('处理实时事件时出错', event.type, error)
        }
      })
    }
  }

  function createConnection() {
    const hub = new HubConnectionBuilder()
      .withUrl(hubPath, {
        // 每次连接与重连都重新获取令牌，过期前会先刷新。
        accessTokenFactory: async () => (await getAccessToken()) ?? '',
      })
      .configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.None)
      .build()

    hub.on('ready', () => {
      attempt = 0
      lastError.value = null
      state.value = 'ready'
      readyEpoch.value++
    })
    hub.on('event', (event: RealtimeEvent) => dispatch(event))
    // 令牌过期或被吊销时服务器会断开连接；只要会话仍然有效，就用新令牌重新连接。
    hub.onclose((error) => {
      if (stopping || connection !== hub) {
        return
      }

      lastError.value = error?.message ?? null
      scheduleReconnect()
    })
    return hub
  }

  function scheduleReconnect() {
    clearTimeout(retryTimer)
    if (!hasSession()) {
      state.value = 'idle'
      return
    }

    state.value = attempt === 0 ? 'reconnecting' : 'disconnected'
    const delay = retryDelays[Math.min(attempt, retryDelays.length - 1)] ?? 30_000
    attempt++
    retryTimer = setTimeout(() => void connect(), delay)
  }

  async function connect() {
    if (!hasSession()) {
      return
    }

    if (connection?.state === HubConnectionState.Connected
      || connection?.state === HubConnectionState.Connecting) {
      return
    }

    stopping = false
    connection ??= createConnection()
    if (state.value !== 'reconnecting' && state.value !== 'disconnected') {
      state.value = 'connecting'
    }

    try {
      await connection.start()
    } catch (error) {
      lastError.value = error instanceof Error ? error.message : String(error)
      scheduleReconnect()
    }
  }

  async function stop() {
    stopping = true
    clearTimeout(retryTimer)
    attempt = 0
    state.value = 'idle'
    const current = connection
    connection = null
    await current?.stop().catch(() => undefined)
  }

  /**
   * 订阅事件。`type` 为 `*` 时订阅全部事件。返回取消订阅的函数。
   */
  function on<T = unknown>(type: string, handler: (event: RealtimeEvent<T>) => void) {
    let set = handlers.get(type)
    if (!set) {
      set = new Set()
      handlers.set(type, set)
    }

    set.add(handler as EventHandler)
    return () => {
      set.delete(handler as EventHandler)
    }
  }

  return { state, readyEpoch, lastError, connect, stop, on }
})
