<script setup lang="ts">
import { useRealtimeStore } from '@/stores/realtime'

const realtime = useRealtimeStore()

const view = computed(() => {
  switch (realtime.state) {
    case 'ready':
      return { label: '实时连接正常', short: '已连接', color: 'bg-success', pulse: false }
    case 'connecting':
      return { label: '正在连接', short: '连接中', color: 'bg-warning', pulse: true }
    case 'reconnecting':
      return { label: '正在重新连接', short: '重连中', color: 'bg-warning', pulse: true }
    case 'disconnected':
      return {
        label: '无法建立实时连接，正在重试',
        short: '未连接',
        color: 'bg-danger',
        pulse: false,
      }
    default:
      return { label: '实时连接未启动', short: '未连接', color: 'bg-fg-3', pulse: false }
  }
})
</script>

<template>
  <n-tooltip placement="bottom">
    <template #trigger>
      <div class="flex cursor-default items-center gap-2 rounded-full px-3 py-1 text-xs text-fg-2 hover:bg-hover">
        <span class="relative flex size-2">
          <span v-if="view.pulse" class="absolute inline-flex size-full animate-ping rounded-full opacity-75" :class="view.color" />
          <span class="relative inline-flex size-2 rounded-full" :class="view.color" />
        </span>
        <span v-if="realtime.state !== 'ready'" class="hidden sm:inline">{{ view.short }}</span>
      </div>
    </template>
    <div>{{ view.label }}</div>
    <div v-if="realtime.lastError && realtime.state !== 'ready'" class="mt-1 max-w-72 text-xs opacity-75">
      {{ realtime.lastError }}
    </div>
  </n-tooltip>
</template>
