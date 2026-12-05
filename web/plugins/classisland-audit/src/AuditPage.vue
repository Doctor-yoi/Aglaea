<script setup lang="ts">
import { computed, h, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  NButton, NCard, NDataTable, NDatePicker, NModal, NSelect, NSpace, NTag, NText, NTime, NTreeSelect, useMessage,
  type DataTableColumns, type SelectOption,
} from 'naive-ui'
import { getErrorMessage, useAccess, useOrg } from 'aglaea-web-sdk'
import {
  clientApi, clientLabel, configApi, CorePermissions, orgTreeOptions, type ClientInfo,
} from 'aglaea-classisland-web'

import { AuditPermissions, auditApi, describe, eventLabel, eventLabels, eventTagType, type AuditRecord } from './api'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const { can } = useAccess()
const { nodes, displayPath } = useOrg()

// 筛选
const orgNodeId = ref<string | null>(null)
const clientId = ref<string | null>(typeof route.query.clientId === 'string' ? route.query.clientId : null)
const event = ref<string | null>(null)
const range = ref<[number, number] | null>(null)

const treeOptions = computed(() => orgTreeOptions(nodes.value, (n) => !can(AuditPermissions.Read, n.id)))
const eventOptions = Object.entries(eventLabels)
  .filter(([key]) => key !== 'DefaultEvent')
  .map(([value, label]) => ({ value, label }))

const clientOptions = ref<SelectOption[]>([])
const searching = ref(false)

function toOption(c: ClientInfo): SelectOption {
  return { value: c.id, label: `${clientLabel(c)}（${displayPath(c.orgNodeId)}）` }
}

async function searchClients(query: string) {
  searching.value = true
  try {
    const page = await clientApi.search(query)
    const selected = clientOptions.value.find((o) => o.value === clientId.value)
    clientOptions.value = [
      ...(selected && !page.items.some((c) => c.id === selected.value) ? [selected] : []),
      ...page.items.map(toOption),
    ]
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    searching.value = false
  }
}

// 记录
const records = ref<AuditRecord[]>([])
const nextBeforeId = ref<number | null>(null)
const loading = ref(false)

function query(beforeId: number | null) {
  return {
    orgNodeId: orgNodeId.value,
    clientId: clientId.value,
    event: event.value,
    from: range.value ? new Date(range.value[0]).toISOString() : null,
    // 日期范围包含结束当天。
    to: range.value ? new Date(range.value[1] + 86_400_000).toISOString() : null,
    beforeId,
    limit: 50,
  }
}

async function load(more = false) {
  loading.value = true
  try {
    const page = await auditApi.list(query(more ? nextBeforeId.value : null))
    records.value = more ? [...records.value, ...page.items] : page.items
    nextBeforeId.value = page.nextBeforeId
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

watch([orgNodeId, clientId, event, range], () => {
  void router.replace({ query: clientId.value ? { clientId: clientId.value } : {} })
  void load()
})

// 换课事件中的科目 ID 显示为名称（需要查看配置的权限，没有时显示“未知科目”）。
const subjects = ref(new Map<string, string>())

async function loadSubjects() {
  if (!can(CorePermissions.ConfigRead)) {
    return
  }

  try {
    const list = await configApi.list('Subject')
    subjects.value = new Map(list.map((s) => [s.key, s.name]))
  } catch {
    // 忽略：只影响显示。
  }
}

onMounted(async () => {
  if (clientId.value) {
    try {
      clientOptions.value = [toOption(await clientApi.get(clientId.value))]
    } catch {
      // 客户端已删除：仍按 ID 筛选。
    }
  }

  await Promise.all([load(), loadSubjects()])
})

// 崩溃堆栈
const stacktrace = ref<string | null>(null)

const columns: DataTableColumns<AuditRecord> = [
  {
    title: '事件时间',
    key: 'timestamp',
    width: 170,
    render: (r) => h(NTime, { time: new Date(r.timestamp), format: 'yyyy-MM-dd HH:mm:ss' }),
  },
  {
    title: '客户端',
    key: 'client',
    width: 220,
    render: (r) => h('div', [
      h('div', r.clientName ?? h(NText, { depth: 3 }, () => '（已删除）')),
      h(NText, { depth: 3, style: 'font-size: 12px' }, () => displayPath(r.orgNodeId)),
    ]),
  },
  {
    title: '事件',
    key: 'event',
    width: 120,
    render: (r) => h(NTag, { size: 'small', type: eventTagType(r.event), bordered: false }, () => eventLabel(r.event)),
  },
  {
    title: '详情',
    key: 'details',
    ellipsis: { tooltip: true },
    render: (r) => {
      const text = describe(r, (id) => subjects.value.get(id))
      if (r.event === 'AppCrashed' && typeof r.details?.Stacktrace === 'string') {
        return h(NSpace, { size: 8, wrap: false, align: 'center' }, () => [
          h(NButton, {
            size: 'tiny',
            onClick: () => (stacktrace.value = r.details!.Stacktrace as string),
          }, () => '查看堆栈'),
          h('span', text),
        ])
      }

      return text
    },
  },
]
</script>

<template>
  <NCard title="客户端审计" size="small">
    <template #header-extra>
      <NButton size="small" :loading="loading" @click="load()">刷新</NButton>
    </template>
    <NSpace style="margin-bottom: 12px" :wrap="true">
      <NTreeSelect
        v-model:value="orgNodeId"
        :options="treeOptions"
        clearable
        filterable
        default-expand-all
        placeholder="全部节点"
        style="width: 220px"
        size="small"
      />
      <NSelect
        v-model:value="clientId"
        :options="clientOptions"
        :loading="searching"
        clearable
        filterable
        remote
        placeholder="全部客户端"
        style="width: 240px"
        size="small"
        @search="searchClients"
        @focus="() => clientOptions.length || searchClients('')"
      />
      <NSelect
        v-model:value="event"
        :options="eventOptions"
        clearable
        placeholder="全部事件"
        style="width: 160px"
        size="small"
      />
      <NDatePicker v-model:value="range" type="daterange" clearable size="small" />
    </NSpace>
    <NDataTable
      :columns="columns"
      :data="records"
      :loading="loading"
      :row-key="(r: AuditRecord) => r.id"
      size="small"
      :bordered="false"
    />
    <div v-if="nextBeforeId !== null" style="text-align: center; margin-top: 12px">
      <NButton size="small" :loading="loading" @click="load(true)">加载更多</NButton>
    </div>
    <NText v-else-if="records.length" depth="3" style="display: block; text-align: center; margin-top: 12px; font-size: 12px">
      没有更多了。审计事件保留 365 天。
    </NText>
  </NCard>

  <NModal
    :show="stacktrace !== null"
    preset="card"
    title="崩溃堆栈"
    style="width: min(900px, 92vw)"
    @update:show="(v: boolean) => !v && (stacktrace = null)"
  >
    <pre class="audit-stack">{{ stacktrace }}</pre>
  </NModal>
</template>

<style scoped>
.audit-stack {
  max-height: 60vh;
  overflow: auto;
  font-size: 12px;
  white-space: pre-wrap;
  word-break: break-all;
}
</style>
