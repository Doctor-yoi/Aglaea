<script setup lang="ts">
import { checkCapabilities, type CapabilityRequirement } from '@/composables/useCapabilities'

/**
 * 按客户端能力启用或禁用功能。能力不足时禁用插槽内容并在提示中说明原因。
 *
 * ```vue
 * <CapabilityGate :available="client.capabilities" requires="screenshot" v-slot="{ disabled }">
 *   <n-button :disabled="disabled">截图</n-button>
 * </CapabilityGate>
 * ```
 */
const props = withDefaults(defineProps<{
  available: readonly string[] | null | undefined
  requires?: CapabilityRequirement | null
  /**
   * 能力不足时隐藏而不是禁用。
   */
  hide?: boolean
}>(), { requires: null, hide: false })

const result = computed(() => checkCapabilities(props.available, props.requires))
</script>

<template>
  <slot v-if="result.ok" :disabled="false" :reason="null" />
  <n-tooltip v-else-if="!hide">
    <template #trigger>
      <span class="inline-flex">
        <slot :disabled="true" :reason="result.reason" />
      </span>
    </template>
    {{ result.reason }}
  </n-tooltip>
</template>
