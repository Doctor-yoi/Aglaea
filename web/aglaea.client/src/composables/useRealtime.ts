import { useRealtimeStore, type RealtimeEvent } from '@/stores/realtime'

/**
 * 在实时连接就绪（收到服务器的 ready）后加载数据，并在断线重连后重新加载，避免遗漏断线期间的变化。
 *
 * 如果实时连接迟迟无法建立，超过 `fallbackMs` 后仍然加载一次，保证页面可用（此时不会实时更新）。
 */
export function useRealtimeReady(load: () => unknown, options: { fallbackMs?: number } = {}) {
  const realtime = useRealtimeStore()
  const fallbackMs = options.fallbackMs ?? 3_000
  let loadedEpoch = -1
  let fallbackTimer: ReturnType<typeof setTimeout> | undefined

  function run() {
    clearTimeout(fallbackTimer)
    loadedEpoch = realtime.readyEpoch
    void load()
  }

  onMounted(() => {
    if (realtime.state === 'ready') {
      run()
    } else {
      fallbackTimer = setTimeout(() => {
        if (loadedEpoch < 0) {
          void load()
        }
      }, fallbackMs)
    }
  })

  watch(() => realtime.readyEpoch, (epoch) => {
    if (epoch !== loadedEpoch) {
      run()
    }
  })

  onBeforeUnmount(() => clearTimeout(fallbackTimer))
}

/**
 * 在组件存活期间订阅实时事件。
 */
export function useRealtimeEvent<T = unknown>(type: string, handler: (event: RealtimeEvent<T>) => void) {
  const realtime = useRealtimeStore()
  const off = realtime.on<T>(type, handler)
  onScopeDispose(off)
}
