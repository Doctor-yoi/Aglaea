<script setup lang="ts">
import { computed, h, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  NAlert, NButton, NCard, NCheckbox, NCheckboxGroup, NDataTable, NEmpty, NModal, NPopconfirm, NRadioButton,
  NRadioGroup, NSelect, NSpace, NSpin, NTag, NText, NTime, useMessage, type DataTableColumns, type SelectOption,
} from 'naive-ui'
import { getErrorMessage, useAccess, useOrg, useRealtimeEvent } from 'aglaea-web-sdk'
import { clientApi, clientLabel, type ClientInfo } from 'aglaea-classisland-web'

import {
  DiagnosticsPermissions, diagnosticsApi, formatSize, prettyContent, pullStatusLabels, snapshotTypes, typeLabel,
  type PullResult, type Snapshot, type SnapshotDetail, type SnapshotType,
} from './api'
import { diffLines, type DiffLine } from './diff'
import SnapshotViewer from './SnapshotViewer.vue'

type ClientDetail = ClientInfo & { capabilities: string[] }

const route = useRoute()
const router = useRouter()
const message = useMessage()
const { can } = useAccess()
const { displayPath } = useOrg()

// 客户端
const clientId = ref<string | null>(typeof route.query.clientId === 'string' ? route.query.clientId : null)
const client = ref<ClientDetail | null>(null)
const clientOptions = ref<SelectOption[]>([])
const searching = ref(false)

function toOption(c: ClientInfo): SelectOption {
  return { value: c.id, label: `${clientLabel(c)}（${displayPath(c.orgNodeId)}）` }
}

async function searchClients(query: string) {
  searching.value = true
  try {
    const page = await clientApi.search(query)
    const items = page.items.filter((c) => can(DiagnosticsPermissions.Pull, c.orgNodeId))
    const selected = client.value && !items.some((c) => c.id === client.value!.id) ? [client.value] : []
    clientOptions.value = [...selected, ...items].map(toOption)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    searching.value = false
  }
}

const canPull = computed(() => client.value !== null && can(DiagnosticsPermissions.Pull, client.value.orgNodeId))

// 拉取
const selectedTypes = ref<SnapshotType[]>(['AppSettings', 'Logs'])
const pulling = ref(false)
const results = ref<PullResult[]>([])

function supported(capability: string) {
  return client.value?.capabilities.includes(capability) ?? false
}

async function pull() {
  if (!client.value) return
  const types = selectedTypes.value.filter((t) => supported(snapshotTypes.find((x) => x.type === t)!.capability))
  if (!types.length) {
    message.warning('请选择客户端支持的内容')
    return
  }

  pulling.value = true
  results.value = []
  try {
    results.value = await diagnosticsApi.pull(client.value.id, types)
    const saved = results.value.filter((r) => r.status === 'Saved').length
    if (saved === results.value.length) {
      message.success(`已拉取 ${saved} 项`)
    } else {
      message.warning(`已拉取 ${saved} 项，${results.value.length - saved} 项失败`)
    }
    await loadSnapshots()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    pulling.value = false
  }
}

// 快照列表
const snapshots = ref<Snapshot[]>([])
const loadingSnapshots = ref(false)
const typeFilter = ref<string>('all')
const checked = ref<string[]>([])

const visibleSnapshots = computed(() =>
  typeFilter.value === 'all' ? snapshots.value : snapshots.value.filter((s) => s.type === typeFilter.value))

async function loadSnapshots() {
  if (!clientId.value) {
    snapshots.value = []
    return
  }

  loadingSnapshots.value = true
  try {
    snapshots.value = await diagnosticsApi.list(clientId.value)
    checked.value = checked.value.filter((id) => snapshots.value.some((s) => s.id === id))
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loadingSnapshots.value = false
  }
}

// 客户端上下线后刷新在线状态，否则页面会一直显示打开时的状态。
async function refreshClient() {
  if (!clientId.value || !client.value) return
  try {
    const latest = await clientApi.get(clientId.value) as ClientDetail
    if (latest.id === clientId.value) client.value = latest
  } catch {
    // 下一次事件再刷新。
  }
}

let refreshTimer: ReturnType<typeof setTimeout> | undefined
useRealtimeEvent('*', (event) => {
  if (event.type.startsWith('clients.')) {
    clearTimeout(refreshTimer)
    refreshTimer = setTimeout(refreshClient, 500)
  }
})

async function loadClient() {
  client.value = null
  results.value = []
  if (!clientId.value) return
  try {
    client.value = await clientApi.get(clientId.value) as ClientDetail
    if (!clientOptions.value.some((o) => o.value === client.value!.id)) {
      clientOptions.value = [toOption(client.value), ...clientOptions.value]
    }
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

watch(clientId, async () => {
  checked.value = []
  void router.replace({ query: clientId.value ? { clientId: clientId.value } : {} })
  await Promise.all([loadClient(), loadSnapshots()])
})

onMounted(() => Promise.all([loadClient(), loadSnapshots()]))

async function remove(s: Snapshot) {
  try {
    await diagnosticsApi.remove(s.id)
    await loadSnapshots()
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

// 查看与对比
const viewing = ref<SnapshotDetail | null>(null)
const loadingDetail = ref(false)

async function view(s: Snapshot) {
  loadingDetail.value = true
  try {
    viewing.value = await diagnosticsApi.get(s.id)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loadingDetail.value = false
  }
}

const comparable = computed(() => {
  if (checked.value.length !== 2) return null
  const [a, b] = checked.value.map((id) => snapshots.value.find((s) => s.id === id)!)
  if (!a || !b || a.type !== b.type) return null
  // 旧的在前。
  return a.createdAt < b.createdAt ? [a, b] as const : [b, a] as const
})

const diff = ref<{ old: Snapshot, new: Snapshot, lines: DiffLine[] | null } | null>(null)

async function compare() {
  if (!comparable.value) return
  const [a, b] = comparable.value
  loadingDetail.value = true
  try {
    const [oldDetail, newDetail] = await Promise.all([diagnosticsApi.get(a.id), diagnosticsApi.get(b.id)])
    diff.value = { old: a, new: b, lines: diffLines(prettyContent(oldDetail.content), prettyContent(newDetail.content)) }
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loadingDetail.value = false
  }
}

const diffChanges = computed(() => diff.value?.lines?.filter((l) => l.kind === 'add' || l.kind === 'remove').length ?? 0)

const columns: DataTableColumns<Snapshot> = [
  { type: 'selection' },
  { title: '内容', key: 'type', width: 120, render: (s) => typeLabel(s.type) },
  {
    title: '拉取时间',
    key: 'createdAt',
    render: (s) => h(NTime, { time: new Date(s.createdAt), format: 'yyyy-MM-dd HH:mm:ss' }),
  },
  { title: '大小', key: 'length', width: 110, render: (s) => formatSize(s.length) },
  {
    title: '操作',
    key: 'actions',
    width: 140,
    render: (s) => h(NSpace, { size: 4 }, () => [
      h(NButton, { size: 'tiny', onClick: () => view(s) }, () => '查看'),
      h(NPopconfirm, { onPositiveClick: () => remove(s) }, {
        trigger: () => h(NButton, { size: 'tiny', type: 'error', quaternary: true }, () => '删除'),
        default: () => '删除这份快照？',
      }),
    ]),
  },
]
</script>

<template>
  <NSpace vertical :size="12">
    <NCard title="客户端诊断" size="small">
      <NSpace align="center" :wrap="true">
        <NSelect
          v-model:value="clientId"
          :options="clientOptions"
          :loading="searching"
          filterable
          remote
          clearable
          placeholder="搜索并选择客户端"
          style="width: 320px"
          size="small"
          @search="searchClients"
          @focus="() => clientOptions.length || searchClients('')"
        />
        <template v-if="client">
          <NTag size="small" :type="client.isOnline ? 'success' : 'default'" :bordered="false">
            {{ client.isOnline ? '在线' : '离线' }}
          </NTag>
          <NText depth="3">{{ displayPath(client.orgNodeId) }}</NText>
        </template>
      </NSpace>

      <template v-if="client">
        <NAlert v-if="!canPull" type="warning" :bordered="false" style="margin-top: 12px">
          没有在该客户端所属节点上拉取诊断信息的权限。
        </NAlert>
        <template v-else>
          <NCheckboxGroup v-model:value="selectedTypes" style="margin-top: 12px">
            <NSpace>
              <NCheckbox
                v-for="t in snapshotTypes"
                :key="t.type"
                :value="t.type"
                :disabled="!supported(t.capability)"
                :label="supported(t.capability) ? t.label : `${t.label}（不支持）`"
              />
            </NSpace>
          </NCheckboxGroup>
          <NSpace align="center" style="margin-top: 12px">
            <NButton type="primary" size="small" :loading="pulling" :disabled="!client.isOnline" @click="pull">
              拉取
            </NButton>
            <NText v-if="!client.isOnline" depth="3">客户端不在线，只能查看已有的快照。</NText>
            <NText v-else-if="pulling" depth="3">正在等待客户端上传，最多 30 秒……</NText>
          </NSpace>
          <NSpace v-if="results.length" style="margin-top: 8px">
            <NTag
              v-for="r in results"
              :key="r.type"
              size="small"
              :bordered="false"
              :type="r.status === 'Saved' ? 'success' : 'error'"
            >
              {{ typeLabel(r.type) }}：{{ pullStatusLabels[r.status] ?? r.status }}
            </NTag>
          </NSpace>
        </template>
      </template>
    </NCard>

    <NCard v-if="clientId" title="快照" size="small">
      <template #header-extra>
        <NSpace>
          <NButton size="small" :disabled="!comparable" :loading="loadingDetail" @click="compare">对比所选</NButton>
          <NButton size="small" :loading="loadingSnapshots" @click="loadSnapshots">刷新</NButton>
        </NSpace>
      </template>
      <NRadioGroup v-model:value="typeFilter" size="small" style="margin-bottom: 12px">
        <NRadioButton value="all">全部</NRadioButton>
        <NRadioButton v-for="t in snapshotTypes" :key="t.type" :value="t.type">{{ t.label }}</NRadioButton>
      </NRadioGroup>
      <NText depth="3" style="display: block; margin-bottom: 8px; font-size: 12px">
        勾选两份同类快照可以对比。每个客户端每种内容保留最近 20 份。
      </NText>
      <NDataTable
        v-model:checked-row-keys="checked"
        :columns="columns"
        :data="visibleSnapshots"
        :loading="loadingSnapshots"
        :row-key="(s: Snapshot) => s.id"
        size="small"
        :bordered="false"
      />
    </NCard>
    <NEmpty v-else description="选择一个客户端开始诊断" style="margin-top: 48px" />
  </NSpace>

  <NModal
    :show="viewing !== null"
    preset="card"
    title="快照内容"
    style="width: min(1100px, 94vw)"
    @update:show="(v: boolean) => !v && (viewing = null)"
  >
    <SnapshotViewer v-if="viewing" :snapshot="viewing" />
  </NModal>

  <NModal
    :show="diff !== null"
    preset="card"
    title="快照对比"
    style="width: min(1100px, 94vw)"
    @update:show="(v: boolean) => !v && (diff = null)"
  >
    <template v-if="diff">
      <NText depth="3" style="display: block; margin-bottom: 8px">
        {{ typeLabel(diff.old.type) }}：{{ new Date(diff.old.createdAt).toLocaleString() }} →
        {{ new Date(diff.new.createdAt).toLocaleString() }}，{{ diffChanges }} 行变化
      </NText>
      <NAlert v-if="diff.lines === null" type="warning" :bordered="false">内容过大，无法对比。</NAlert>
      <NEmpty v-else-if="diffChanges === 0" description="两份快照内容相同" />
      <div v-else class="diag-diff">
        <div v-for="(line, i) in diff.lines" :key="i" class="diag-diff-line" :class="line.kind">
          <span class="no">{{ line.oldNo ?? '' }}</span>
          <span class="no">{{ line.newNo ?? '' }}</span>
          <span class="sign">{{ line.kind === 'add' ? '+' : line.kind === 'remove' ? '-' : ' ' }}</span>
          <span class="text">{{ line.text }}</span>
        </div>
      </div>
    </template>
  </NModal>

  <NSpin v-if="loadingDetail && !diff && !viewing" class="diag-loading" />
</template>

<style scoped>
.diag-diff {
  max-height: 64vh;
  overflow: auto;
  font-family: ui-monospace, monospace;
  font-size: 12px;
  border-radius: 4px;
  background: rgba(128, 128, 128, 0.06);
}

.diag-diff-line {
  display: flex;
  white-space: pre;
}

.diag-diff-line.add {
  background: rgba(99, 226, 183, 0.16);
}

.diag-diff-line.remove {
  background: rgba(232, 128, 128, 0.18);
}

.diag-diff-line.skip {
  opacity: 0.55;
  font-style: italic;
  justify-content: center;
  padding: 2px 0;
}

.diag-diff-line .no {
  width: 44px;
  flex: none;
  text-align: right;
  padding-right: 8px;
  opacity: 0.45;
  user-select: none;
}

.diag-diff-line .sign {
  width: 16px;
  flex: none;
  user-select: none;
}

.diag-loading {
  position: fixed;
  right: 24px;
  bottom: 24px;
}
</style>
