<script setup lang="ts">
import type { DropdownOption } from 'naive-ui'
import { ChevronBack, EllipsisHorizontal } from '@vicons/ionicons5'

import type { ClientDetailDto, ClientDto } from '@/api/components'
import {
  ApproveClient,
  DeleteClient,
  GetClient,
  GetClientDuplicates,
  MergeClient,
  MoveClient,
  RejectClient,
  UpdateClient,
} from '@/api/services/Clients'
import { clientActions, type ClientAction } from '@/clientActions'
import CapabilityGate from '@/components/CapabilityGate.vue'
import OrgNodeSelect from '@/components/OrgNodeSelect.vue'
import PageHeader from '@/components/PageHeader.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { capabilityLabel } from '@/composables/useCapabilities'
import { useRealtimeEvent, useRealtimeReady } from '@/composables/useRealtime'
import { useOrgStore } from '@/stores/org'
import type { ClientRealtimeEventData } from '@/stores/realtime'
import { getErrorMessage, isApiError } from '@/utils/errors'
import { copyText, formatBytes, formatDateTime, formatRelative, formatSince } from '@/utils/format'
import BatchActionModal from './BatchActionModal.vue'
import { approvalLabels, approvalTagTypes, clientName } from './clientDisplay'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const dialog = useDialog()
const org = useOrgStore()
const { can } = useAccess()

const id = computed(() => String(route.params.id))
const detail = ref<ClientDetailDto | null>(null)
const duplicates = ref<ClientDto[]>([])
const notFound = ref(false)

const client = computed(() => detail.value?.client ?? null)
const info = computed(() => detail.value?.info ?? null)
const canManage = computed(() => !!client.value && can(Permissions.ClientsManage, client.value.orgNodeId))

async function load() {
  try {
    const result = await GetClient({ pathParams: { id: id.value } })
    detail.value = result
    notFound.value = false
    duplicates.value = result.client.hasSuspectedDuplicates
      ? await GetClientDuplicates({ pathParams: { id: id.value } })
      : []
  } catch (error) {
    if (isApiError(error) && (error.status === 404 || error.status === 403)) {
      notFound.value = true
      detail.value = null
    } else {
      message.error(getErrorMessage(error))
    }
  }
}

useRealtimeReady(load)
watch(id, load)

useRealtimeEvent<ClientRealtimeEventData>('*', ({ type, data }) => {
  if (!type.startsWith('clients.') || !client.value) {
    return
  }

  const isSelf = data.clientId === client.value.id
  if (isSelf && type === 'clients.merged' && data.mergedIntoClientId) {
    message.info('此客户端已被合并')
    void router.replace({ name: 'client-detail', params: { id: data.mergedIntoClientId } })
  } else if (isSelf && type === 'clients.removed') {
    notFound.value = true
    detail.value = null
  } else if (isSelf || duplicates.value.some((d) => d.id === data.clientId)) {
    void load()
  }
})

// 操作
const busy = ref(false)

async function perform(action: () => Promise<unknown>, success: string) {
  busy.value = true
  try {
    await action()
    message.success(success)
    await load()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    busy.value = false
  }
}

function approve() {
  void perform(() => ApproveClient({ pathParams: { id: id.value } }), '已批准')
}

function reject() {
  dialog.warning({
    title: `拒绝 ${clientName(client.value!)}`,
    content: client.value!.isOnline ? '客户端会被断开。' : undefined,
    positiveText: '拒绝',
    negativeText: '取消',
    onPositiveClick: () => perform(() => RejectClient({ pathParams: { id: id.value } }), '已拒绝'),
  })
}

const showEdit = ref(false)
const editForm = reactive({ displayName: '', note: '' })

function openEdit() {
  editForm.displayName = client.value?.displayName ?? ''
  editForm.note = client.value?.note ?? ''
  showEdit.value = true
}

async function saveEdit() {
  showEdit.value = false
  await perform(() => UpdateClient({
    pathParams: { id: id.value },
    data: { displayName: editForm.displayName.trim() || null, note: editForm.note.trim() || null },
  }), '已保存')
}

const showMove = ref(false)
const moveTarget = ref<string | null>(null)

async function move() {
  const target = moveTarget.value
  if (!target) {
    return
  }

  showMove.value = false
  await perform(() => MoveClient({ pathParams: { id: id.value }, data: { orgNodeId: target } }), '已移动')
}

function remove() {
  dialog.warning({
    title: `删除 ${clientName(client.value!)}`,
    content: '客户端重新注册后会作为新客户端出现。',
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await DeleteClient({ pathParams: { id: id.value } })
        message.success('已删除')
        await router.replace({ name: 'clients', query: { node: client.value?.orgNodeId } })
      } catch (error) {
        message.error(getErrorMessage(error))
      }
    },
  })
}

function merge(source: ClientDto) {
  dialog.warning({
    title: '合并客户端',
    content: `${clientName(source)}（${org.displayPath(source.orgNodeId)}）将被删除，当前客户端继承它的节点、名称、备注和审批状态。`,
    positiveText: '合并',
    negativeText: '取消',
    onPositiveClick: () => perform(
      () => MergeClient({ pathParams: { id: id.value }, data: { sourceClientId: source.id } }),
      '已合并',
    ),
  })
}

const moreOptions = computed<DropdownOption[]>(() => [
  { key: 'move', label: '移动到…' },
  { key: 'copy', label: '复制 CUID' },
  { type: 'divider', key: 'd' },
  { key: 'delete', label: '删除', props: { class: 'text-danger!' } },
])

function onMore(key: string) {
  if (key === 'move') {
    moveTarget.value = null
    showMove.value = true
  } else if (key === 'copy') {
    void copyText(client.value!.cuid).then(() => message.success('已复制'))
  } else if (key === 'delete') {
    remove()
  }
}

// 插件提供的操作
const pluginActions = computed(() => clientActions.value
  .filter((a) => !a.permission || (client.value && can(a.permission, client.value.orgNodeId))))
const runningAction = ref<string | null>(null)
// 需要填写表单的操作在弹窗中执行。
const formAction = ref<ClientAction | null>(null)
const showFormAction = ref(false)
const formActionClients = computed(() => (client.value ? [client.value] : []))

async function runAction(action: ClientAction) {
  if (action.form) {
    formAction.value = action
    showFormAction.value = true
    return
  }

  runningAction.value = action.id
  try {
    const result = await action.run([id.value])
    const failure = result?.failed?.[0]
    if (failure) {
      message.error(failure.message)
    } else {
      message.success(`${action.label}：已执行`)
    }
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    runningAction.value = null
  }
}

// 展示
type Row = [label: string, value: string | null | undefined]

const overview = computed<Row[]>(() => {
  const c = client.value
  if (!c) {
    return []
  }

  return [
    ['节点', org.displayPath(c.orgNodeId)],
    ['状态', c.isOnline ? `已在线 ${formatSince(detail.value?.sessionOpenedAt)}` : `离线 · ${formatRelative(c.lastSeenAt)}`],
    ['IP', c.lastIp],
    ['版本', c.clientVersion],
    ['注册时间', formatDateTime(c.registeredAt)],
    ['CUID', c.cuid],
    ['备注', c.note],
  ]
})

const system = computed<Row[]>(() => {
  const i = info.value
  if (!i) {
    return []
  }

  return [
    ['计算机名', i.computerName],
    ['操作系统', i.osDescription],
    ['架构', i.architecture],
    ['运行时', i.runtime],
    ['处理器', i.cpu],
    ['内存', i.memoryBytes == null ? null : formatBytes(i.memoryBytes)],
    ['序列号', i.machineSerial],
    ['系统启动', i.bootTime ? formatDateTime(i.bootTime) : null],
    ['客户端启动', i.clientStartTime ? formatDateTime(i.clientStartTime) : null],
  ]
})

function visible(rows: Row[]) {
  return rows.filter(([, value]) => value)
}
</script>

<template>
  <div class="mx-auto max-w-4xl">
    <RouterLink
      :to="{ name: 'clients', query: client ? { node: client.orgNodeId } : {} }"
      class="mb-3 inline-flex items-center gap-1 text-sm text-fg-3 no-underline hover:text-fg"
    >
      <n-icon :component="ChevronBack" />客户端
    </RouterLink>

    <n-result v-if="notFound" status="404" title="客户端不存在" class="mt-16" />

    <template v-else-if="client">
      <PageHeader :title="clientName(client)">
        <template #title>
          <span class="flex items-center gap-2.5">
            <span
              class="size-2.5 shrink-0 rounded-full"
              :class="client.isOnline ? 'bg-success' : 'bg-fg-3 opacity-40'"
              :title="client.isOnline ? '在线' : '离线'"
            />
            <span class="truncate">{{ clientName(client) }}</span>
            <n-tag v-if="client.approvalState !== 'Approved'" size="small" :bordered="false" :type="approvalTagTypes[client.approvalState]">
              {{ approvalLabels[client.approvalState] }}
            </n-tag>
          </span>
        </template>

        <template v-if="canManage">
          <n-button v-if="client.approvalState !== 'Approved'" type="primary" size="small" :loading="busy" @click="approve">批准</n-button>
          <n-button v-if="client.approvalState !== 'Rejected'" size="small" :disabled="busy" @click="reject">拒绝</n-button>
          <n-button size="small" :disabled="busy" @click="openEdit">编辑</n-button>
          <n-dropdown trigger="click" :options="moreOptions" @select="onMore">
            <n-button size="small" quaternary>
              <template #icon><n-icon :component="EllipsisHorizontal" /></template>
            </n-button>
          </n-dropdown>
        </template>
      </PageHeader>

      <n-alert v-if="duplicates.length" type="warning" :bordered="false" class="mb-6" title="疑似同一台电脑">
        <ul class="m-0 list-none p-0">
          <li v-for="d in duplicates" :key="d.id" class="flex items-center gap-3 py-1">
            <RouterLink :to="{ name: 'client-detail', params: { id: d.id } }" class="text-inherit">{{ clientName(d) }}</RouterLink>
            <span class="text-fg-3 text-xs">{{ org.displayPath(d.orgNodeId) }} · {{ d.isOnline ? '在线' : formatRelative(d.lastSeenAt) }}</span>
            <n-button v-if="canManage && can(Permissions.ClientsManage, d.orgNodeId)" size="tiny" class="ml-auto" @click="merge(d)">
              合并到此客户端
            </n-button>
          </li>
        </ul>
      </n-alert>

      <n-alert
        v-if="client.approvalState === 'Approved' && !client.isOnline"
        type="default"
        :bordered="false"
        class="mb-6"
        title="客户端离线"
      >
        如果客户端正在运行却一直显示离线：请确认客户端能访问服务器的 gRPC 端口（Docker 部署默认为 8081），
        并且这条连接没有经过系统代理。客户端日志中搜索“命令流”可以看到连接错误；服务器日志会记录每次上线、离线以及握手被拒绝的原因。
      </n-alert>

      <div v-if="pluginActions.length" class="mb-8 flex flex-wrap gap-2">
        <CapabilityGate v-for="action in pluginActions" :key="action.id" v-slot="{ disabled }" :available="detail?.capabilities" :requires="action.requires">
          <n-button
            size="small"
            :disabled="disabled || !client.isOnline || (runningAction !== null && runningAction !== action.id)"
            :loading="runningAction === action.id"
            @click="runAction(action)"
          >
            <template v-if="action.icon" #icon><n-icon :component="action.icon" /></template>
            {{ action.label }}
          </n-button>
        </CapabilityGate>
      </div>

      <div class="space-y-8">
        <section>
          <dl class="info-grid">
            <template v-for="[label, value] in visible(overview)" :key="label">
              <dt>{{ label }}</dt>
              <dd class="break-all">{{ value }}</dd>
            </template>
          </dl>
        </section>

        <section v-if="visible(system).length">
          <h2 class="section-title">系统</h2>
          <dl class="info-grid">
            <template v-for="[label, value] in visible(system)" :key="label">
              <dt>{{ label }}</dt>
              <dd class="break-all">{{ value }}</dd>
            </template>
          </dl>
        </section>

        <section v-if="info?.networkInterfaces?.length">
          <h2 class="section-title">网卡</h2>
          <dl class="info-grid">
            <template v-for="nic in info.networkInterfaces" :key="nic.name">
              <dt class="truncate" :title="nic.name">{{ nic.name }}</dt>
              <dd>
                {{ nic.ipAddresses.join('、') || '—' }}
                <span v-if="nic.macAddress" class="ml-2 font-mono text-xs text-fg-3">{{ nic.macAddress }}</span>
              </dd>
            </template>
          </dl>
        </section>

        <section v-if="info?.displays?.length">
          <h2 class="section-title">显示器</h2>
          <dl class="info-grid">
            <template v-for="(display, index) in info.displays" :key="index">
              <dt class="truncate">{{ display.name || `显示器 ${index + 1}` }}</dt>
              <dd>
                {{ display.width }} × {{ display.height }}
                <template v-if="display.scale">· {{ Math.round(display.scale * 100) }}%</template>
                <template v-if="display.isPrimary">· 主显示器</template>
              </dd>
            </template>
          </dl>
        </section>

        <section>
          <h2 class="section-title">能力</h2>
          <div v-if="detail?.capabilities.length" class="flex flex-wrap gap-1.5">
            <n-tooltip v-for="c in detail.capabilities" :key="c">
              <template #trigger>
                <n-tag size="small" :bordered="false">{{ capabilityLabel(c) }}</n-tag>
              </template>
              <span class="font-mono">{{ c }}</span>
            </n-tooltip>
          </div>
          <span v-else class="text-sm text-fg-3">{{ client.isOnline ? '无' : '客户端上线后显示' }}</span>
        </section>
      </div>
    </template>

    <n-modal v-model:show="showEdit" preset="card" title="编辑客户端" class="max-w-md">
      <n-form @submit.prevent="saveEdit">
        <n-form-item label="显示名称">
          <n-input v-model:value="editForm.displayName" :placeholder="client?.computerName ?? ''" maxlength="128" />
        </n-form-item>
        <n-form-item label="备注">
          <n-input v-model:value="editForm.note" type="textarea" :autosize="{ minRows: 2, maxRows: 6 }" maxlength="1024" />
        </n-form-item>
      </n-form>
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showEdit = false">取消</n-button>
          <n-button type="primary" @click="saveEdit">保存</n-button>
        </div>
      </template>
    </n-modal>

    <n-modal v-model:show="showMove" preset="card" title="移动客户端" class="max-w-md">
      <OrgNodeSelect v-model:value="moveTarget" :selectable="(n) => can(Permissions.ClientsManage, n.id)" placeholder="目标节点" />
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showMove = false">取消</n-button>
          <n-button type="primary" :disabled="!moveTarget || moveTarget === client?.orgNodeId" @click="move">移动</n-button>
        </div>
      </template>
    </n-modal>

    <BatchActionModal v-model:show="showFormAction" :action="formAction" :clients="formActionClients" />
  </div>
</template>

<style scoped>
@reference "@/styles/main.css";

.section-title {
  @apply mb-3 text-sm font-medium text-fg-2;
}

.info-grid {
  @apply m-0 grid grid-cols-[8rem_1fr] gap-x-6 gap-y-2.5 text-sm;
}

.info-grid dt {
  @apply text-fg-3;
}

.info-grid dd {
  @apply m-0;
}
</style>
