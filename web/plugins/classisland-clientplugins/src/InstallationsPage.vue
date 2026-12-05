<script setup lang="ts">
import { computed, h, onMounted, ref } from 'vue'
import { NBadge, NButton, NDataTable, NSelect, NSpace, NTag, NText, NTime, NTooltip, useMessage,
  type DataTableColumns } from 'naive-ui'
import { getErrorMessage, useAccess, useRealtimeEvent } from 'aglaea-web-sdk'

import { clientPluginApi, ClientPluginPermissions, installStateLabels, installStateTypes,
  type ClientPluginInstallation, type ClientPluginPackage } from './api'

const message = useMessage()
const { can } = useAccess()
const canManage = computed(() => can(ClientPluginPermissions.Manage))

const packages = ref<ClientPluginPackage[]>([])
const pluginId = ref<string | null>(null)
const rows = ref<ClientPluginInstallation[]>([])
const loading = ref(false)

const pluginOptions = computed(() => packages.value.map((p) => ({ label: `${p.name}（${p.pluginId}）`, value: p.pluginId })))
const nameOf = (id: string) => packages.value.find((p) => p.pluginId === id)?.name ?? id

async function load() {
  loading.value = true
  try {
    if (packages.value.length === 0) {
      packages.value = await clientPluginApi.packages()
    }
    rows.value = await clientPluginApi.installations({ pluginId: pluginId.value ?? undefined })
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

// 客户端上下线时刷新在线状态。
let timer: ReturnType<typeof setTimeout> | undefined
useRealtimeEvent('*', (event) => {
  if (event.type.startsWith('clients.')) {
    clearTimeout(timer)
    timer = setTimeout(load, 1000)
  }
})

async function sync(row: ClientPluginInstallation) {
  try {
    await clientPluginApi.sync(row.clientId)
    message.success('已请求重新推送。')
    setTimeout(load, 1500)
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

const columns = computed<DataTableColumns<ClientPluginInstallation>>(() => [
  {
    title: '客户端',
    key: 'clientName',
    ellipsis: { tooltip: true },
    render: (r) => h(NSpace, { size: 6, align: 'center', wrap: false }, {
      default: () => [
        h(NBadge, { dot: true, type: r.isOnline ? 'success' : 'default', processing: r.isOnline }),
        r.clientName ?? r.clientId,
      ],
    }),
  },
  { title: '插件', key: 'pluginId', ellipsis: { tooltip: true }, render: (r) => nameOf(r.pluginId) },
  { title: '版本', key: 'version', width: 110 },
  {
    title: '状态',
    key: 'state',
    width: 130,
    render: (r) => {
      const tag = h(NTag, { size: 'small', bordered: false, type: installStateTypes[r.state] },
        { default: () => installStateLabels[r.state] })
      return r.message ? h(NTooltip, null, { trigger: () => tag, default: () => r.message }) : tag
    },
  },
  {
    title: '说明',
    key: 'message',
    ellipsis: { tooltip: true },
    render: (r) => r.message ?? '',
  },
  {
    title: '更新时间',
    key: 'updatedAt',
    width: 170,
    render: (r) => h(NTime, { time: new Date(r.updatedAt), format: 'yyyy-MM-dd HH:mm:ss' }),
  },
  ...(canManage.value
    ? [{
        title: '',
        key: 'actions',
        width: 100,
        render: (r: ClientPluginInstallation) => h(NButton, {
          size: 'tiny', quaternary: true, disabled: !r.isOnline, onClick: () => sync(r),
        }, { default: () => '重新推送' }),
      }]
    : []),
])
</script>

<template>
  <NSpace vertical :size="12">
    <NSpace justify="space-between" align="center">
      <NSpace align="center">
        <NSelect v-model:value="pluginId" :options="pluginOptions" clearable placeholder="全部插件"
                 style="width: 280px" @update:value="load" />
        <NText depth="3">客户端上线、上报能力或分配变化时自动更新。</NText>
      </NSpace>
      <NButton size="small" :loading="loading" @click="load">刷新</NButton>
    </NSpace>
    <NDataTable :columns="columns" :data="rows" :loading="loading" size="small"
                :row-key="(r: ClientPluginInstallation) => `${r.clientId}/${r.pluginId}`" />
  </NSpace>
</template>
