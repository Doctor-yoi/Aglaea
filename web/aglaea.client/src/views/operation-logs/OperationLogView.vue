<script setup lang="ts">
import { NTag, NText, type DataTableColumns, type SelectOption } from 'naive-ui'

import type { OperationLogDto } from '@/api/components'
import { ListOperationLogs } from '@/api/services/OperationLogs'
import { ListUsers } from '@/api/services/Users'
import PageHeader from '@/components/PageHeader.vue'
import { useOrgStore } from '@/stores/org'
import { getErrorMessage } from '@/utils/errors'
import { formatDateTime } from '@/utils/format'

const pageSize = 50

const route = useRoute()
const router = useRouter()
const message = useMessage()
const org = useOrgStore()

function queryString(key: string) {
  const value = route.query[key]
  return typeof value === 'string' && value ? value : null
}

function setQuery(patch: Record<string, string | null>, resetPage = true) {
  const query: Record<string, string> = {}
  for (const [key, value] of Object.entries({ ...route.query, ...(resetPage ? { page: null } : {}), ...patch })) {
    if (typeof value === 'string' && value) {
      query[key] = value
    }
  }

  void router.replace({ query })
}

const userId = computed(() => queryString('user'))
const result = computed(() => queryString('result'))
const page = computed(() => Math.max(1, Number(queryString('page') ?? 1)))
const range = computed<[number, number] | null>(() => {
  const from = Number(queryString('from'))
  const to = Number(queryString('to'))
  return from && to ? [from, to] : null
})

function setRange(value: [number, number] | null) {
  setQuery({ from: value ? String(value[0]) : null, to: value ? String(value[1]) : null })
}

const resultOptions: SelectOption[] = [
  { label: '成功', value: 'ok' },
  { label: '失败', value: 'failed' },
]

// 用户列表需要管理用户或授予角色的权限，没有时只是不显示用户筛选。
const userOptions = ref<SelectOption[]>([])
onMounted(async () => {
  try {
    userOptions.value = (await ListUsers()).map((u) => ({ label: u.displayName, value: u.id }))
  } catch {
    userOptions.value = []
  }
})

const items = ref<OperationLogDto[]>([])
const total = ref(0)
const loading = ref(false)

async function load() {
  loading.value = true
  try {
    const dayEnd = range.value ? range.value[1] + 86_400_000 : null
    const response = await ListOperationLogs({
      params: {
        UserId: userId.value ?? undefined,
        Succeeded: result.value ? result.value === 'ok' : undefined,
        From: range.value ? new Date(range.value[0]).toISOString() : undefined,
        To: dayEnd ? new Date(dayEnd).toISOString() : undefined,
        Offset: (page.value - 1) * pageSize,
        Limit: pageSize,
      },
    })
    items.value = response.items
    total.value = response.total
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

watch(() => route.query, (value, old) => {
  if (route.name === 'operation-logs' && JSON.stringify(value) !== JSON.stringify(old)) {
    void load()
  }
})
onMounted(load)

function details(log: OperationLogDto): [string, string | null][] {
  return [
    ['请求', `${log.method} ${log.path}`],
    ['状态码', `${log.statusCode} · ${log.durationMs} ms`],
    ['节点', log.orgNodeId ? org.displayPath(log.orgNodeId) : null],
    ['对象', log.targetId ? `${log.targetType ?? ''} ${log.targetId}`.trim() : null],
    ['来源', log.source === 'kernel' ? null : `插件 ${log.source}`],
    ['客户端', log.userAgent],
  ]
}

const columns = computed<DataTableColumns<OperationLogDto>>(() => [
  {
    type: 'expand',
    renderExpand: (log) => h('dl', { class: 'm-0 grid grid-cols-[6rem_1fr] gap-x-4 gap-y-1.5 text-xs' },
      details(log).filter(([, value]) => value).flatMap(([label, value]) => [
        h('dt', { class: 'text-fg-3' }, label),
        h('dd', { class: 'm-0 break-all font-mono' }, value!),
      ])),
  },
  { title: '时间', key: 'timestamp', width: 170, render: (log) => formatDateTime(log.timestamp) },
  { title: '用户', key: 'userName', width: 140, ellipsis: { tooltip: true }, render: (log) => log.userName ?? '—' },
  {
    title: '操作',
    key: 'action',
    minWidth: 200,
    render: (log) => h('div', { class: 'flex items-center gap-2' }, [
      log.summary ? h('span', log.summary) : h(NText, { depth: 3 }, { default: () => log.action }),
      log.succeeded ? null : h(NTag, { size: 'small', bordered: false, type: 'error' }, { default: () => `失败 ${log.statusCode}` }),
    ]),
  },
  {
    title: 'IP',
    key: 'remoteIp',
    width: 140,
    render: (log) => h(NText, { depth: 3 }, { default: () => log.remoteIp ?? '' }),
  },
])
</script>

<template>
  <div class="mx-auto flex h-[calc(100vh-3.5rem-3rem)] min-h-[480px] max-w-6xl flex-col">
    <PageHeader title="操作日志" />

    <div class="mb-3 flex flex-wrap items-center gap-2">
      <n-select
        v-if="userOptions.length"
        :value="userId"
        :options="userOptions"
        placeholder="用户"
        clearable
        filterable
        :style="{ width: '11rem' }"
        @update:value="(v: string | null) => setQuery({ user: v })"
      />
      <n-select :value="result" :options="resultOptions" placeholder="结果" clearable class="w-28!" @update:value="(v: string | null) => setQuery({ result: v })" />
      <n-date-picker :value="range" type="daterange" clearable class="w-64!" @update:value="setRange" />
    </div>

    <n-data-table
      class="flex-1"
      flex-height
      remote
      :columns="columns"
      :data="items"
      :loading="loading"
      :row-key="(log: OperationLogDto) => log.id"
      :bordered="false"
      size="small"
    />
    <div class="mt-3 flex items-center justify-end gap-4">
      <span class="text-xs text-fg-3">共 {{ total }} 条</span>
      <n-pagination
        v-if="total > pageSize"
        :page="page"
        :page-size="pageSize"
        :item-count="total"
        @update:page="(p: number) => setQuery({ page: p > 1 ? String(p) : null }, false)"
      />
    </div>
  </div>
</template>
