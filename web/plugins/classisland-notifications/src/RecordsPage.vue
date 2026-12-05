<script setup lang="ts">
import { h, onMounted, ref } from 'vue'
import { NButton, NDataTable, NDrawer, NDrawerContent, NSpace, NTag, NText, NTime, useMessage,
  type DataTableColumns } from 'naive-ui'
import { getErrorMessage } from 'aglaea-web-sdk'

import { contentSummary, deliveryCounts, notificationApi, type NotificationRecord } from './api'
import DeliveryResult from './DeliveryResult.vue'

const message = useMessage()
const records = ref<NotificationRecord[]>([])
const loading = ref(false)
const current = ref<NotificationRecord | null>(null)

async function load() {
  loading.value = true
  try {
    records.value = await notificationApi.records(undefined, 200)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

const columns: DataTableColumns<NotificationRecord> = [
  {
    title: '时间',
    key: 'sentAt',
    width: 180,
    render: (r) => h(NTime, { time: new Date(r.sentAt), format: 'yyyy-MM-dd HH:mm:ss' }),
  },
  {
    title: '来源',
    key: 'source',
    width: 160,
    ellipsis: { tooltip: true },
    render: (r) => r.scheduleId
      ? h(NTag, { size: 'small', bordered: false, type: 'info' }, { default: () => `定时：${r.scheduleName}` })
      : h(NTag, { size: 'small', bordered: false }, { default: () => '手动发送' }),
  },
  { title: '内容', key: 'content', ellipsis: { tooltip: true }, render: (r) => contentSummary(r.notification) },
  {
    title: '送达',
    key: 'deliveries',
    width: 100,
    render: (r) => {
      const c = deliveryCounts(r.deliveries)
      return `${c.sent} / ${c.total}`
    },
  },
  {
    title: '',
    key: 'actions',
    width: 80,
    render: (r) => h(NButton, { size: 'tiny', quaternary: true, onClick: () => (current.value = r) },
      { default: () => '详情' }),
  },
]
</script>

<template>
  <NSpace vertical :size="12">
    <NSpace justify="space-between" align="center">
      <NText depth="3">最近 200 条发送记录。</NText>
      <NButton size="small" :loading="loading" @click="load">刷新</NButton>
    </NSpace>
    <NDataTable :columns="columns" :data="records" :loading="loading" size="small"
                :row-key="(r: NotificationRecord) => r.id" />

    <NDrawer :show="current !== null" :width="480" @update:show="(v: boolean) => !v && (current = null)">
      <NDrawerContent v-if="current" title="发送详情" closable>
        <NSpace vertical :size="12">
          <NText depth="3"><NTime :time="new Date(current.sentAt)" format="yyyy-MM-dd HH:mm:ss" /></NText>
          <div>
            <NText strong>{{ current.notification.mask || '集控通知' }}</NText>
            <div style="white-space: pre-wrap; margin-top: 4px">{{ current.notification.content }}</div>
          </div>
          <DeliveryResult :deliveries="current.deliveries" />
        </NSpace>
      </NDrawerContent>
    </NDrawer>
  </NSpace>
</template>
