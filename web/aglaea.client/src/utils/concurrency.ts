export type Settled<T, R> = { item: T, ok: true, value: R } | { item: T, ok: false, error: unknown }

/**
 * 以有限的并发数依次处理每一项，收集每一项的结果（不会因单项失败而中断）。
 */
export async function mapSettled<T, R>(items: readonly T[], worker: (item: T) => Promise<R>, limit = 6) {
  const results: Settled<T, R>[] = []
  let next = 0
  async function run() {
    while (next < items.length) {
      const index = next++
      const item = items[index]!
      try {
        results[index] = { item, ok: true, value: await worker(item) }
      } catch (error) {
        results[index] = { item, ok: false, error }
      }
    }
  }

  await Promise.all(Array.from({ length: Math.min(limit, items.length) }, run))
  return results
}
