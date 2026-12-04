import { toValue, type MaybeRefOrGetter } from 'vue'
import { checkCapabilities, hasCapability, type CapabilityRequirement } from 'aglaea-web-sdk'

export {
  checkCapabilities,
  hasCapability,
  partitionByCapability,
  type CapabilityCheck,
  type CapabilityRequirement,
} from 'aglaea-web-sdk'

/**
 * 内核已知的客户端能力名称。插件可以通过 {@link registerCapabilityLabels} 补充。
 */
const labels = reactive<Record<string, string>>({
  notify: '提醒',
  restart: '重启',
  screenshot: '截图',
  'config.delivery.components': '下发组件配置',
  'config.pull.logs': '拉取日志',
  'plugin.install': '安装插件',
  'plugin.channel': '插件消息通道',
})

export function registerCapabilityLabels(values: Record<string, string>) {
  Object.assign(labels, values)
}

/**
 * 已知名称的能力。
 */
export function knownCapabilities() {
  return Object.keys(labels)
}

/**
 * 能力的显示名称。`plugin:<id>@<version>` 显示为“插件 <id>”。
 */
export function capabilityLabel(capability: string) {
  const known = labels[capability]
  if (known) {
    return known
  }

  const plugin = /^plugin:([^@]+)(?:@(.+))?$/.exec(capability)
  return plugin ? `插件 ${plugin[1]}` : capability
}

/**
 * 查看单个客户端时，按其能力决定功能是否可用。
 */
export function useClientCapabilities(capabilities: MaybeRefOrGetter<readonly string[] | null | undefined>) {
  const list = computed(() => toValue(capabilities) ?? [])
  return {
    capabilities: list,
    has: (capability: string) => hasCapability(list.value, capability),
    check: (requirement: CapabilityRequirement | null | undefined) => checkCapabilities(list.value, requirement),
  }
}
