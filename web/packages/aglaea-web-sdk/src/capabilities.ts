/**
 * 功能需要的客户端能力。字符串数组表示需要全部能力。
 */
export type CapabilityRequirement = string | readonly string[]

export interface CapabilityCheck {
  ok: boolean
  missing: string[]
  /**
   * 能力不足时的原因，如“需要客户端支持 screenshot 能力”。
   */
  reason: string | null
}

function requiredList(requirement: CapabilityRequirement | null | undefined): readonly string[] {
  if (!requirement) {
    return []
  }

  return typeof requirement === 'string' ? [requirement] : requirement
}

/**
 * 判断能力是否满足要求。`plugin:<id>` 不带版本时匹配该插件的任意版本。
 */
export function hasCapability(available: readonly string[], capability: string) {
  if (available.includes(capability)) {
    return true
  }

  return capability.startsWith('plugin:') && !capability.includes('@')
    && available.some((c) => c.startsWith(`${capability}@`))
}

export function checkCapabilities(
  available: readonly string[] | null | undefined,
  requirement: CapabilityRequirement | null | undefined,
): CapabilityCheck {
  const missing = requiredList(requirement).filter((c) => !hasCapability(available ?? [], c))
  return {
    ok: missing.length === 0,
    missing,
    reason: missing.length ? `需要客户端支持 ${missing.join('、')} 能力` : null,
  }
}

/**
 * 批量操作前按能力划分客户端：支持的执行，不支持的跳过并列出原因。
 */
export function partitionByCapability<T>(
  items: readonly T[],
  capabilitiesOf: (item: T) => readonly string[] | null | undefined,
  requirement: CapabilityRequirement | null | undefined,
) {
  const supported: T[] = []
  const skipped: { item: T, missing: string[] }[] = []
  for (const item of items) {
    const result = checkCapabilities(capabilitiesOf(item), requirement)
    if (result.ok) {
      supported.push(item)
    } else {
      skipped.push({ item, missing: result.missing })
    }
  }

  return { supported, skipped }
}
