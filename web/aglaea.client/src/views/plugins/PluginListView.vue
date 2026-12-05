<script setup lang="ts">
import { NButton, NSpace, NTag, NText, type DataTableColumns, type UploadCustomRequestOptions } from 'naive-ui'
import type { VNode } from 'vue'
import { CloudUploadOutline } from '@vicons/ionicons5'

import type { PluginDto, PluginListDto, PluginPendingAction } from '@/api/components'
import {
  DisablePlugin,
  EnablePlugin,
  ListPlugins,
  UninstallPlugin,
  UploadPlugin,
} from '@/api/services/Plugins'
import PageHeader from '@/components/PageHeader.vue'
import { usePluginStore } from '@/stores/plugins'
import { getErrorMessage } from '@/utils/errors'

const message = useMessage()
const webPlugins = usePluginStore()
const dialog = useDialog()

const list = ref<PluginListDto | null>(null)
const loading = ref(false)
const uploading = ref(false)
const busy = ref<string | null>(null)

const plugins = computed(() => list.value?.items ?? [])
const nameOf = (id: string) => plugins.value.find((p) => p.id === id)?.name ?? id

async function load() {
  loading.value = true
  try {
    list.value = await ListPlugins()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function upload({ file, onFinish, onError }: UploadCustomRequestOptions) {
  if (!file.file) {
    onError()
    return
  }

  uploading.value = true
  try {
    const plugin = await UploadPlugin({ data: { package: file.file } })
    message.success(`已上传 ${plugin.name} ${plugin.pendingVersion ?? plugin.version}`)
    onFinish()
    await load()
  } catch (error) {
    message.error(getErrorMessage(error, '上传失败'))
    onError()
  } finally {
    uploading.value = false
  }
}

async function run(plugin: PluginDto, action: () => Promise<PluginListDto>) {
  busy.value = plugin.id
  try {
    list.value = await action()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    busy.value = null
  }
}

function confirmDependents(plugin: PluginDto, title: string, positiveText: string, action: () => Promise<PluginListDto>) {
  const dependents = plugin.requiredBy.map(nameOf)
  if (dependents.length === 0 && positiveText !== '卸载') {
    void run(plugin, action)
    return
  }

  dialog.warning({
    title,
    content: dependents.length ? `以下插件依赖它，将无法加载：${dependents.join('、')}` : undefined,
    positiveText,
    negativeText: '取消',
    onPositiveClick: () => run(plugin, action),
  })
}

function enable(plugin: PluginDto) {
  void run(plugin, () => EnablePlugin({ pathParams: { id: plugin.id } }))
}

function disable(plugin: PluginDto) {
  confirmDependents(plugin, `停用「${plugin.name}」`, '停用', () => DisablePlugin({ pathParams: { id: plugin.id } }))
}

function uninstall(plugin: PluginDto) {
  if (plugin.pendingAction === 'Install') {
    void run(plugin, () => UninstallPlugin({ pathParams: { id: plugin.id } }))
    return
  }

  confirmDependents(plugin, `卸载「${plugin.name}」`, '卸载', () => UninstallPlugin({ pathParams: { id: plugin.id } }))
}

const pendingLabels: Record<PluginPendingAction, string> = {
  None: '',
  Install: '重启后安装',
  Update: '重启后更新',
  Uninstall: '重启后卸载',
  Enable: '重启后启用',
  Disable: '重启后停用',
}

function statusTag(plugin: PluginDto) {
  if (plugin.status === 'Loaded') {
    return h(NTag, { size: 'small', bordered: false, type: 'success' }, { default: () => '运行中' })
  }

  if (plugin.status === 'Failed') {
    return h(NTag, { size: 'small', bordered: false, type: 'error' }, { default: () => '加载失败' })
  }

  if (plugin.status === 'Disabled') {
    return h(NTag, { size: 'small', bordered: false }, { default: () => '已停用' })
  }

  return h(NTag, { size: 'small', bordered: false }, { default: () => '未安装' })
}

function dependencyText(plugin: PluginDto) {
  const parts: string[] = []
  if (plugin.dependencies.length) {
    parts.push(`依赖 ${plugin.dependencies.map((d) => d.isRequired ? nameOf(d.id) : `${nameOf(d.id)}（可选）`).join('、')}`)
  }

  if (plugin.requiredBy.length) {
    parts.push(`被 ${plugin.requiredBy.map(nameOf).join('、')} 依赖`)
  }

  return parts.join(' · ')
}

const columns: DataTableColumns<PluginDto> = [
  {
    type: 'expand',
    expandable: (row) => row.permissions.length > 0 || row.capabilities.length > 0 || !!row.description,
    renderExpand: (row) => h('div', { class: 'grid gap-2 py-1 pl-2 text-sm' }, [
      row.description ? h('div', row.description) : null,
      row.permissions.length
        ? h('div', [
            h(NText, { depth: 3 }, { default: () => '权限点　' }),
            row.permissions.map((p) => `${p.name}（${p.id}）`).join('、'),
          ])
        : null,
      row.capabilities.length
        ? h('div', [h(NText, { depth: 3 }, { default: () => '客户端能力　' }), row.capabilities.join('、')])
        : null,
      row.url ? h('a', { href: row.url, target: '_blank', rel: 'noopener', class: 'text-primary' }, row.url) : null,
    ]),
  },
  {
    title: '插件',
    key: 'name',
    minWidth: 260,
    render: (row) => h('div', { class: 'py-1' }, [
      h('div', { class: 'flex items-center gap-2' }, [
        h('span', { class: 'font-medium' }, row.name),
        row.isBuiltin ? h(NTag, { size: 'tiny', bordered: false }, { default: () => '内置' }) : null,
      ]),
      h(NText, { depth: 3, class: 'font-mono text-xs' }, { default: () => row.id }),
      row.error ? h(NText, { type: 'error', tag: 'div', class: 'mt-1 text-xs' }, { default: () => row.error }) : null,
      webPlugins.errors[row.id]
        ? h(NText, { type: 'error', tag: 'div', class: 'mt-1 text-xs' }, { default: () => `前端加载失败：${webPlugins.errors[row.id]}` })
        : null,
      dependencyText(row) ? h(NText, { depth: 3, tag: 'div', class: 'mt-1 text-xs' }, { default: () => dependencyText(row) }) : null,
    ]),
  },
  {
    title: '版本',
    key: 'version',
    width: 140,
    render: (row) => row.pendingVersion && row.pendingVersion !== row.version && row.status
      ? `${row.version} → ${row.pendingVersion}`
      : row.pendingVersion ?? row.version,
  },
  { title: '作者', key: 'author', width: 120, ellipsis: { tooltip: true } },
  {
    title: '状态',
    key: 'status',
    width: 190,
    render: (row) => h(NSpace, { size: 4, wrap: false }, {
      default: () => [
        statusTag(row),
        row.pendingAction !== 'None'
          ? h(NTag, { size: 'small', bordered: false, type: 'warning' }, { default: () => pendingLabels[row.pendingAction] })
          : null,
      ],
    }),
  },
  {
    title: '',
    key: 'actions',
    width: 150,
    align: 'right',
    render: (row) => {
      const loadingRow = busy.value === row.id
      const buttons: VNode[] = []
      if (row.pendingAction === 'Install') {
        buttons.push(h(NButton, { size: 'small', quaternary: true, loading: loadingRow, onClick: () => uninstall(row) }, { default: () => '取消安装' }))
      } else if (row.pendingAction !== 'Uninstall') {
        buttons.push(row.isEnabled
          ? h(NButton, { size: 'small', quaternary: true, loading: loadingRow, onClick: () => disable(row) }, { default: () => '停用' })
          : h(NButton, { size: 'small', quaternary: true, loading: loadingRow, onClick: () => enable(row) }, { default: () => '启用' }))
        if (!row.isBuiltin) {
          buttons.push(h(NButton, { size: 'small', quaternary: true, type: 'error', disabled: loadingRow, onClick: () => uninstall(row) }, { default: () => '卸载' }))
        }
      }

      return h(NSpace, { size: 4, justify: 'end', wrap: false }, { default: () => buttons })
    },
  },
]

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-6xl">
    <PageHeader title="插件">
      <n-upload accept=".cipx" :show-file-list="false" :custom-request="upload" :disabled="uploading">
        <n-button type="primary" :loading="uploading">
          <template #icon><n-icon :component="CloudUploadOutline" /></template>
          上传插件
        </n-button>
      </n-upload>
    </PageHeader>

    <n-alert v-if="list?.restartRequired" type="warning" :show-icon="false" class="mb-4">
      有变更需要重启服务器后生效
    </n-alert>

    <n-data-table
      :columns="columns"
      :data="plugins"
      :loading="loading"
      :row-key="(row: PluginDto) => row.id"
      :bordered="false"
      :scroll-x="860"
    />
  </div>
</template>
