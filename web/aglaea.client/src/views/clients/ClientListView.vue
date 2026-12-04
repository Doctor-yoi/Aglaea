<script setup lang="ts">
import {
  NIcon,
  NTag,
  NText,
  NTooltip,
  type DataTableColumns,
  type DataTableRowKey,
  type SelectOption,
} from 'naive-ui'
import { CopyOutline, SearchOutline } from '@vicons/ionicons5'
import { RouterLink } from 'vue-router'

import type { ClientApprovalState, ClientDto } from '@/api/components'
import { ApproveClient, DeleteClient, ListClients, MoveClient, RejectClient } from '@/api/services/Clients'
import { clientActions, type ClientAction } from '@/clientActions'
import ClientSummary from '@/components/ClientSummary.vue'
import OrgNodeSelect from '@/components/OrgNodeSelect.vue'
import OrgTree from '@/components/OrgTree.vue'
import PageHeader from '@/components/PageHeader.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { capabilityLabel, knownCapabilities } from '@/composables/useCapabilities'
import { useDebouncedFn } from '@/composables/useDebounced'
import { useRealtimeEvent, useRealtimeReady } from '@/composables/useRealtime'
import type { ClientRealtimeEventData } from '@/stores/realtime'
import { useOrgStore } from '@/stores/org'
import { mapSettled } from '@/utils/concurrency'
import { getErrorMessage } from '@/utils/errors'
import { formatRelative } from '@/utils/format'
import BatchActionModal from './BatchActionModal.vue'
import { approvalLabels, approvalTagTypes, clientName } from './clientDisplay'

const pageSize = 50

const route = useRoute()
const router = useRouter()
const message = useMessage()
const dialog = useDialog()
const org = useOrgStore()
const { can } = useAccess()

// 筛选条件保存在 URL 中，便于分享与刷新。
function queryString(key: string) {
  const value = route.query[key]
  return typeof value === 'string' && value ? value : null
}

// 未选择节点时显示全部有权查看的客户端；根节点等同于全部。
const nodeId = computed(() => {
  const id = queryString('node')
  return id && id !== org.rootId && org.byId.get(id)?.accessible ? id : null
})
const rootAccessible = computed(() => !!org.rootId && !!org.byId.get(org.rootId)?.accessible)

function selectNode(id: string | null) {
  setQuery({ node: id === org.rootId ? null : id })
}
const approvalState = computed(() => queryString('state') as ClientApprovalState | null)
const online = computed(() => queryString('online'))
const capability = computed(() => queryString('cap'))
const page = computed(() => Math.max(1, Number(queryString('page') ?? 1)))
const search = ref(queryString('q') ?? '')

function setQuery(patch: Record<string, string | null | undefined>, resetPage = true) {
  const query: Record<string, string> = {}
  for (const [key, value] of Object.entries({ ...route.query, ...(resetPage ? { page: null } : {}), ...patch })) {
    if (typeof value === 'string' && value) {
      query[key] = value
    }
  }

  void router.replace({ query })
}

const applySearch = useDebouncedFn(() => setQuery({ q: search.value.trim() || null }), 300)
watch(search, applySearch)

const stateOptions: SelectOption[] = [
  { label: '待审批', value: 'Pending' },
  { label: '已批准', value: 'Approved' },
  { label: '已拒绝', value: 'Rejected' },
]
const onlineOptions: SelectOption[] = [
  { label: '在线', value: 'true' },
  { label: '离线', value: 'false' },
]
const capabilityOptions = computed<SelectOption[]>(() => knownCapabilities()
  .map((c) => ({ label: capabilityLabel(c), value: c })))

// 数据
const items = ref<ClientDto[]>([])
const total = ref(0)
const loading = ref(false)
const checkedKeys = ref<DataTableRowKey[]>([])

async function load() {
  loading.value = true
  try {
    const result = await ListClients({
      params: {
        OrgNodeId: nodeId.value ?? undefined,
        Search: queryString('q') ?? undefined,
        ApprovalState: approvalState.value ?? undefined,
        Online: online.value == null ? undefined : online.value === 'true',
        Capability: capability.value ?? undefined,
        Offset: (page.value - 1) * pageSize,
        Limit: pageSize,
      },
    })
    items.value = result.items
    total.value = result.total
    const visible = new Set(result.items.map((c) => c.id))
    checkedKeys.value = checkedKeys.value.filter((k) => visible.has(String(k)))
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

useRealtimeReady(load)
watch(() => route.query, (value, old) => {
  if (route.name === 'clients' && JSON.stringify(value) !== JSON.stringify(old)) {
    void load()
  }
})

// 实时更新：在线状态直接更新当前行，其它变化合并后重新加载。
const reload = useDebouncedFn(load, 600)
useRealtimeEvent<ClientRealtimeEventData>('*', ({ type, data }) => {
  if (!type.startsWith('clients.')) {
    return
  }

  const row = items.value.find((c) => c.id === data.clientId)
  if (row && (type === 'clients.online' || type === 'clients.offline')) {
    row.isOnline = type === 'clients.online'
    row.lastSeenAt = new Date().toISOString()
    if (online.value == null) {
      return
    }
  }

  reload()
})

// 表格
const columns = computed<DataTableColumns<ClientDto>>(() => [
  { type: 'selection' },
  {
    title: '名称',
    key: 'name',
    minWidth: 200,
    render: (row) => h('div', { class: 'flex items-center gap-2' }, [
      h('span', {
        class: ['size-2 shrink-0 rounded-full', row.isOnline ? 'bg-success' : 'bg-fg-3 opacity-40'],
        title: row.isOnline ? '在线' : '离线',
      }),
      h(RouterLink, { to: { name: 'client-detail', params: { id: row.id } }, class: 'truncate text-inherit no-underline hover:underline' }, {
        default: () => clientName(row),
      }),
      row.displayName && row.computerName
        ? h(NText, { depth: 3, class: 'truncate text-xs' }, { default: () => row.computerName })
        : null,
      row.hasSuspectedDuplicates
        ? h(NTooltip, null, {
            trigger: () => h(NIcon, { component: CopyOutline, class: 'text-warning shrink-0' }),
            default: () => '疑似重装',
          })
        : null,
    ]),
  },
  {
    title: '审批',
    key: 'approvalState',
    width: 90,
    render: (row) => row.approvalState === 'Approved'
      ? h(NText, { depth: 3 }, { default: () => approvalLabels.Approved })
      : h(NTag, { size: 'small', bordered: false, type: approvalTagTypes[row.approvalState] }, {
          default: () => approvalLabels[row.approvalState],
        }),
  },
  {
    title: '节点',
    key: 'orgNodeId',
    minWidth: 160,
    ellipsis: { tooltip: true },
    render: (row) => org.displayPath(row.orgNodeId).replace(/^[^/]+ \/ /, ''),
  },
  { title: 'IP', key: 'lastIp', width: 130, render: (row) => row.lastIp ?? '' },
  { title: '版本', key: 'clientVersion', width: 100, render: (row) => row.clientVersion ?? '' },
  {
    title: '最后通信',
    key: 'lastSeenAt',
    width: 110,
    render: (row) => row.isOnline ? h(NText, { type: 'success' }, { default: () => '在线' }) : formatRelative(row.lastSeenAt),
  },
])

// 批量操作
const selected = computed(() => {
  const keys = new Set(checkedKeys.value.map(String))
  return items.value.filter((c) => keys.has(c.id))
})
const canManage = computed(() => can(Permissions.ClientsManage))
const batchPluginActions = computed(() => clientActions.value.filter((a) => a.batch))
const busy = ref(false)

async function runBatch(label: string, worker: (client: ClientDto) => Promise<unknown>, clients = selected.value) {
  busy.value = true
  const results = await mapSettled(clients, worker)
  busy.value = false
  const failed = results.filter((r) => !r.ok)
  if (failed.length === 0) {
    message.success(`已${label} ${results.length} 台`)
  } else {
    const first = failed[0]!
    message.error(`${label}失败 ${failed.length} 台：${getErrorMessage(first.ok ? null : first.error)}`)
  }

  checkedKeys.value = []
  await load()
}

function approveSelected() {
  const targets = selected.value.filter((c) => c.approvalState !== 'Approved')
  void runBatch('批准', (c) => ApproveClient({ pathParams: { id: c.id } }), targets)
}

function rejectSelected() {
  dialog.warning({
    title: `拒绝 ${selected.value.length} 台客户端`,
    content: '在线的客户端会被断开。',
    positiveText: '拒绝',
    negativeText: '取消',
    onPositiveClick: () => {
      const targets = selected.value.filter((c) => c.approvalState !== 'Rejected')
      void runBatch('拒绝', (c) => RejectClient({ pathParams: { id: c.id } }), targets)
    },
  })
}

function deleteSelected() {
  dialog.warning({
    title: `删除 ${selected.value.length} 台客户端`,
    content: '客户端重新注册后会作为新客户端出现。',
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: () => void runBatch('删除', (c) => DeleteClient({ pathParams: { id: c.id } })),
  })
}

const showMove = ref(false)
const moveTarget = ref<string | null>(null)

function moveSelected() {
  const target = moveTarget.value
  if (!target) {
    return
  }

  showMove.value = false
  void runBatch('移动', (c) => MoveClient({ pathParams: { id: c.id }, data: { orgNodeId: target } }))
}

const batchAction = ref<ClientAction | null>(null)
const showBatchAction = ref(false)

function openBatchAction(action: ClientAction) {
  batchAction.value = action
  showBatchAction.value = true
}

const pendingSelected = computed(() => selected.value.some((c) => c.approvalState !== 'Approved'))
</script>

<template>
  <div class="flex h-[calc(100vh-3.5rem-3rem)] min-h-[480px] gap-6">
    <OrgTree class="w-60 shrink-0" :selected-id="nodeId ?? (rootAccessible ? org.rootId : null)" @select="selectNode">
      <template v-if="!rootAccessible" #header>
        <button
          type="button"
          class="mb-1 cursor-pointer rounded-md border-0 px-2 py-1.5 text-left text-sm text-inherit"
          :class="nodeId ? 'bg-transparent hover:bg-hover' : 'bg-brand-primary-soft text-brand-primary'"
          @click="selectNode(null)"
        >
          全部客户端
        </button>
      </template>
    </OrgTree>

    <section class="flex min-w-0 flex-1 flex-col">
      <PageHeader :title="nodeId ? org.byId.get(nodeId)?.name ?? '客户端' : '客户端'" />

      <ClientSummary v-if="nodeId" :node-id="nodeId" compact class="mb-5" />

      <div class="mb-3 flex flex-wrap items-center gap-2">
        <n-input v-model:value="search" placeholder="名称、IP 或 ID" clearable class="w-60!">
          <template #prefix><n-icon :component="SearchOutline" /></template>
        </n-input>
        <n-select :value="approvalState" :options="stateOptions" placeholder="审批状态" clearable class="w-32!" @update:value="(v: string | null) => setQuery({ state: v })" />
        <n-select :value="online" :options="onlineOptions" placeholder="在线状态" clearable class="w-28!" @update:value="(v: string | null) => setQuery({ online: v })" />
        <n-select :value="capability" :options="capabilityOptions" placeholder="能力" clearable filterable tag class="w-40!" @update:value="(v: string | null) => setQuery({ cap: v })" />
      </div>

      <div v-if="selected.length" class="mb-3 flex flex-wrap items-center gap-2 rounded-md bg-hover px-3 py-2 text-sm">
        <span class="mr-2">已选 {{ selected.length }} 台</span>
        <template v-if="canManage">
          <n-button v-if="pendingSelected" size="small" type="primary" :loading="busy" @click="approveSelected">批准</n-button>
          <n-button size="small" :disabled="busy" @click="rejectSelected">拒绝</n-button>
          <n-button size="small" :disabled="busy" @click="moveTarget = null; showMove = true">移动</n-button>
          <n-button size="small" type="error" secondary :disabled="busy" @click="deleteSelected">删除</n-button>
        </template>
        <n-button v-for="action in batchPluginActions" :key="action.id" size="small" :disabled="busy" @click="openBatchAction(action)">
          {{ action.label }}
        </n-button>
        <n-button size="small" quaternary class="ml-auto" @click="checkedKeys = []">取消选择</n-button>
      </div>

      <n-data-table
        v-model:checked-row-keys="checkedKeys"
        class="flex-1"
        flex-height
        remote
        :columns="columns"
        :data="items"
        :loading="loading"
        :row-key="(row: ClientDto) => row.id"
        :bordered="false"
        :scroll-x="900"
        size="small"
      />
      <div v-if="total > pageSize" class="mt-3 flex justify-end">
        <n-pagination
          :page="page"
          :page-size="pageSize"
          :item-count="total"
          @update:page="(p: number) => setQuery({ page: p > 1 ? String(p) : null }, false)"
        />
      </div>
      <div v-else-if="total > 0" class="mt-3 text-right text-xs text-fg-3">共 {{ total }} 台</div>
    </section>

    <n-modal v-model:show="showMove" preset="card" :title="`移动 ${selected.length} 台客户端`" class="max-w-md">
      <OrgNodeSelect v-model:value="moveTarget" :selectable="(n) => can(Permissions.ClientsManage, n.id)" placeholder="目标节点" />
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showMove = false">取消</n-button>
          <n-button type="primary" :disabled="!moveTarget" @click="moveSelected">移动</n-button>
        </div>
      </template>
    </n-modal>

    <BatchActionModal v-model:show="showBatchAction" :action="batchAction" :clients="selected" @done="checkedKeys = []" />
  </div>
</template>
