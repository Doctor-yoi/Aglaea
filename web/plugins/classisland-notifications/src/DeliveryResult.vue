<script setup lang="ts">
import { computed } from 'vue'
import { NDataTable, NTag, NText, type DataTableColumns } from 'naive-ui'
import { h } from 'vue'

import { deliveryCounts, deliveryStatusLabels, type NotificationDelivery } from './api'

const props = defineProps<{ deliveries: NotificationDelivery[] }>()

const counts = computed(() => deliveryCounts(props.deliveries))
// 未送达的排在前面。
const rows = computed(() => [...props.deliveries].sort((a, b) =>
  Number(a.status === 'Sent') - Number(b.status === 'Sent') || a.name.localeCompare(b.name)))

const columns: DataTableColumns<NotificationDelivery> = [
  { title: '客户端', key: 'name', ellipsis: { tooltip: true } },
  {
    title: '结果',
    key: 'status',
    width: 100,
    render: (row) => h(NTag, { size: 'small', bordered: false, type: row.status === 'Sent' ? 'success' : 'warning' },
      { default: () => deliveryStatusLabels[row.status] }),
  },
]
</script>

<template>
  <div>
    <NText>
      已发送 <NText strong>{{ counts.sent }}</NText> / {{ counts.total }} 台<template v-if="counts.skipped">，{{ counts.skipped }} 台未送达（不在线或不支持）</template>
    </NText>
    <NDataTable v-if="deliveries.length" :columns="columns" :data="rows" size="small" :max-height="280"
                :row-key="(r: NotificationDelivery) => r.clientId" style="margin-top: 8px" />
    <NText v-else depth="3" style="display: block; margin-top: 8px">所选范围内没有已批准的客户端。</NText>
  </div>
</template>
