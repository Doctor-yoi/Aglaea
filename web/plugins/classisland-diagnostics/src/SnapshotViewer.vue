<script setup lang="ts">
import { computed, h, ref } from 'vue'
import { NButton, NDataTable, NInput, NSelect, NSpace, NTag, NText, type DataTableColumns } from 'naive-ui'

import { levelName, parseLogs, prettyContent, typeLabel, type LogEntry, type SnapshotDetail } from './api'

const props = defineProps<{ snapshot: SnapshotDetail }>()

const logs = computed(() => (props.snapshot.type === 'Logs' ? parseLogs(props.snapshot.content) : null))
const text = computed(() => prettyContent(props.snapshot.content))

// 日志筛选
const minLevel = ref(0)
const search = ref('')
const levelOptions = [
  { value: 0, label: '全部级别' },
  { value: 2, label: '信息及以上' },
  { value: 3, label: '警告及以上' },
  { value: 4, label: '错误及以上' },
]

const filteredLogs = computed(() => {
  const q = search.value.trim().toLowerCase()
  return (logs.value ?? []).filter((e) => e.level >= minLevel.value
    && (!q || e.message.toLowerCase().includes(q) || e.category.toLowerCase().includes(q)))
})

function levelType(level: number): 'error' | 'warning' | 'info' | 'default' {
  return level >= 4 ? 'error' : level === 3 ? 'warning' : level === 2 ? 'info' : 'default'
}

const logColumns: DataTableColumns<LogEntry> = [
  { title: '时间', key: 'time', width: 180, render: (e) => e.time.replace('T', ' ').slice(0, 23) },
  {
    title: '级别',
    key: 'level',
    width: 110,
    render: (e) => h(NTag, { size: 'small', bordered: false, type: levelType(e.level) }, () => levelName(e.level)),
  },
  { title: '分类', key: 'category', width: 220, ellipsis: { tooltip: true } },
  {
    title: '消息',
    key: 'message',
    render: (e) => e.exception
      ? h('div', [h('div', e.message), h('pre', { class: 'diag-exception' }, e.exception)])
      : e.message,
  },
]

function download() {
  const blob = new Blob([props.snapshot.content], { type: 'application/json' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = `${props.snapshot.type}-${props.snapshot.createdAt.slice(0, 19).replace(/[:T]/g, '')}.json`
  a.click()
  URL.revokeObjectURL(url)
}
</script>

<template>
  <NSpace vertical :size="12">
    <NSpace justify="space-between" align="center">
      <NText depth="3">{{ typeLabel(snapshot.type) }} · {{ new Date(snapshot.createdAt).toLocaleString() }}</NText>
      <NButton size="small" @click="download">下载原始内容</NButton>
    </NSpace>

    <template v-if="logs">
      <NSpace>
        <NSelect v-model:value="minLevel" :options="levelOptions" size="small" style="width: 140px" />
        <NInput v-model:value="search" size="small" clearable placeholder="搜索消息或分类" style="width: 240px" />
        <NText depth="3" style="line-height: 28px">{{ filteredLogs.length }} / {{ logs.length }} 条</NText>
      </NSpace>
      <NDataTable
        :columns="logColumns"
        :data="filteredLogs"
        size="small"
        :bordered="false"
        :max-height="520"
        virtual-scroll
      />
    </template>
    <pre v-else class="diag-content">{{ text }}</pre>
  </NSpace>
</template>

<style scoped>
.diag-content {
  max-height: 60vh;
  overflow: auto;
  font-size: 12px;
  margin: 0;
  padding: 8px;
  border-radius: 4px;
  background: rgba(128, 128, 128, 0.08);
}

:deep(.diag-exception) {
  font-size: 11px;
  white-space: pre-wrap;
  word-break: break-all;
  opacity: 0.8;
  margin: 4px 0 0;
}
</style>
