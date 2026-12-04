/**
 * 合并短时间内的多次调用，只在最后一次调用后 `delay` 毫秒执行一次。
 */
export function useDebouncedFn(fn: () => unknown, delay = 500) {
  let timer: ReturnType<typeof setTimeout> | undefined
  onScopeDispose(() => clearTimeout(timer))
  return () => {
    clearTimeout(timer)
    timer = setTimeout(() => void fn(), delay)
  }
}
