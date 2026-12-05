<script setup lang="ts">
import type { ClientSummaryDto } from '@/api/components'
import { GetOrgNodeClientSummary } from '@/api/services/Clients'
import { capabilityLabel } from '@/composables/useCapabilities'
import { useDebouncedFn } from '@/composables/useDebounced'
import { useRealtimeEvent, useRealtimeReady } from '@/composables/useRealtime'
import { getErrorMessage } from '@/utils/errors'

/**
 * 节点（含后代节点）的客户端统计与能力覆盖。
 */
const props = withDefaults(defineProps<{ nodeId: string, compact?: boolean }>(), { compact: false })

const summary = ref<ClientSummaryDto | null>(null)
const error = ref<string | null>(null)

async function load() {
  try {
    summary.value = await GetOrgNodeClientSummary({ pathParams: { id: props.nodeId } })
    error.value = null
  } catch (e) {
    error.value = getErrorMessage(e)
  }
}

useRealtimeReady(load)
watch(() => props.nodeId, () => {
  summary.value = null
  void load()
})

// 统计不区分事件来源节点，任何客户端事件都刷新一次（合并短时间内的多次事件）。
const reload = useDebouncedFn(load, 800)
useRealtimeEvent('*', (event) => {
  if (event.type.startsWith('clients.')) {
    reload()
  }
})

const coverage = computed(() => {
  const s = summary.value
  if (!s) {
    return []
  }

  return Object.entries(s.capabilities)
    .map(([capability, count]) => ({
      capability,
      label: capabilityLabel(capability),
      count,
      percent: s.approved ? Math.round((count / s.approved) * 100) : 0,
    }))
    .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label, 'zh-CN'))
})

const stats = computed(() => summary.value
  ? [
      { label: '客户端', value: summary.value.total },
      { label: '在线', value: summary.value.online },
      { label: '待审批', value: summary.value.pending, warn: summary.value.pending > 0 },
      { label: '已拒绝', value: summary.value.rejected },
    ]
  : [])
</script>

<template>
  <div>
    <n-alert v-if="error" type="error" :show-icon="false">{{ error }}</n-alert>
    <n-skeleton v-else-if="!summary" text :repeat="3" />
    <template v-else>
      <div class="flex flex-wrap gap-x-10 gap-y-3">
        <div v-for="stat in stats" :key="stat.label">
          <div class="text-2xl font-semibold tabular-nums" :class="{ 'text-warning': stat.warn }">{{ stat.value }}</div>
          <div class="text-xs text-fg-3">{{ stat.label }}</div>
        </div>
      </div>
      <div v-if="!compact && coverage.length" class="mt-6 grid gap-x-10 gap-y-3 sm:grid-cols-2">
        <div v-for="item in coverage" :key="item.capability" :title="item.capability">
          <div class="mb-1 flex justify-between text-sm">
            <span>{{ item.label }}</span>
            <span class="tabular-nums text-fg-3">{{ item.count }} / {{ summary.approved }} 台</span>
          </div>
          <n-progress type="line" :percentage="item.percent" :show-indicator="false" :height="4" />
        </div>
      </div>
    </template>
  </div>
</template>
