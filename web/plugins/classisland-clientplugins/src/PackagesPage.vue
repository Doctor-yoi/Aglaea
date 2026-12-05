<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { NAlert, NButton, NCard, NDescriptions, NDescriptionsItem, NEmpty, NModal, NSpace, NTag, NText,
  NPopconfirm, useMessage } from 'naive-ui'
import { getErrorMessage, useAccess } from 'aglaea-web-sdk'

import { clientPluginApi, ClientPluginPermissions, formatSize, type ClientPluginAssignment,
  type ClientPluginPackage } from './api'
import TargetPicker from './TargetPicker.vue'

const message = useMessage()
const { can } = useAccess()
const canManage = computed(() => can(ClientPluginPermissions.Manage))

const packages = ref<ClientPluginPackage[]>([])
const assignments = ref<ClientPluginAssignment[]>([])
const loading = ref(false)

const assigning = ref<ClientPluginPackage | null>(null)
// 对话框关闭动画期间保持标题不变。
const assigningName = ref('')
const orgNodeIds = ref<string[]>([])
const clientIds = ref<string[]>([])
const saving = ref(false)

async function load() {
  loading.value = true
  try {
    ;[packages.value, assignments.value] = await Promise.all([clientPluginApi.packages(), clientPluginApi.assignments()])
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

function assignmentsOf(pluginId: string) {
  return assignments.value.filter((a) => a.pluginId === pluginId)
}

// 已不可用的插件包（服务端插件被卸载）仍有分配时单独列出，方便清理。
const orphanAssignments = computed(() => {
  const ids = new Set(packages.value.map((p) => p.pluginId))
  return assignments.value.filter((a) => !ids.has(a.pluginId))
})

function openAssign(pkg: ClientPluginPackage) {
  assigning.value = pkg
  assigningName.value = pkg.name
  orgNodeIds.value = []
  clientIds.value = []
}

async function submitAssign() {
  const pkg = assigning.value
  if (!pkg) {
    return
  }
  const targets = [
    ...orgNodeIds.value.map((id) => ['OrgNode', id] as const),
    ...clientIds.value.map((id) => ['Client', id] as const),
  ]
  if (targets.length === 0) {
    message.warning('请选择至少一个节点或客户端。')
    return
  }
  saving.value = true
  const errors: string[] = []
  for (const [type, id] of targets) {
    try {
      await clientPluginApi.assign(pkg.pluginId, type, id)
    } catch (error) {
      errors.push(getErrorMessage(error))
    }
  }
  saving.value = false
  if (errors.length) {
    message.warning(`${targets.length - errors.length} 个目标已分配，${errors.length} 个失败：${errors[0]}`)
  } else {
    message.success('已分配。在线且支持的客户端会立即开始安装。')
  }
  assigning.value = null
  await load()
}

async function unassign(assignment: ClientPluginAssignment) {
  try {
    await clientPluginApi.unassign(assignment.id)
    message.success('已取消分配。不再被分配覆盖的客户端会卸载该插件。')
    await load()
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

function targetLabel(a: ClientPluginAssignment) {
  return `${a.targetType === 'OrgNode' ? '节点' : '客户端'}：${a.targetName ?? a.targetId}`
}
</script>

<template>
  <NSpace vertical :size="16">
    <NSpace justify="space-between" align="center">
      <NText depth="3">
        服务端插件内嵌的 ClassIsland 客户端插件。分配给节点后，节点下（含子节点）使用 v3 协议连接的客户端会校验服务器签名并安装。
      </NText>
      <NButton size="small" :loading="loading" @click="load">刷新</NButton>
    </NSpace>

    <NEmpty v-if="!loading && packages.length === 0" description="没有可下发的客户端插件">
      <template #extra>
        <NText depth="3">在“插件”页上传在 manifest.yml 中声明了 clientPackage 的服务端插件，重启服务器后会出现在这里。</NText>
      </template>
    </NEmpty>

    <NCard v-for="pkg in packages" :key="pkg.pluginId" size="small">
      <template #header>
        <NSpace align="center" :size="8">
          <span>{{ pkg.name }}</span>
          <NTag size="small" :bordered="false">{{ pkg.version }}</NTag>
        </NSpace>
      </template>
      <template #header-extra>
        <NButton v-if="canManage" size="small" type="primary" @click="openAssign(pkg)">分配</NButton>
      </template>
      <NSpace vertical :size="12">
        <NText v-if="pkg.description" depth="2">{{ pkg.description }}</NText>
        <NDescriptions :column="2" size="small" label-placement="left">
          <NDescriptionsItem label="插件 ID"><NText code>{{ pkg.pluginId }}</NText></NDescriptionsItem>
          <NDescriptionsItem label="来自">{{ pkg.sourcePluginName }}</NDescriptionsItem>
          <NDescriptionsItem label="大小">{{ formatSize(pkg.size) }}</NDescriptionsItem>
          <NDescriptionsItem label="最低客户端版本">{{ pkg.minClientVersion ?? '不限' }}</NDescriptionsItem>
          <NDescriptionsItem label="SHA-256" :span="2">
            <NText code style="word-break: break-all">{{ pkg.sha256 }}</NText>
          </NDescriptionsItem>
        </NDescriptions>
        <div>
          <NText depth="3" style="margin-right: 8px">分配给：</NText>
          <NText v-if="assignmentsOf(pkg.pluginId).length === 0" depth="3">尚未分配</NText>
          <NSpace v-else :size="6" style="display: inline-flex">
            <NPopconfirm v-for="a in assignmentsOf(pkg.pluginId)" :key="a.id" :disabled="!canManage"
                         @positive-click="unassign(a)">
              <template #trigger>
                <NTag size="small" :closable="canManage" :type="a.targetType === 'OrgNode' ? 'info' : 'default'"
                      @close.stop>
                  {{ targetLabel(a) }}
                </NTag>
              </template>
              取消分配“{{ targetLabel(a) }}”？不再被分配覆盖的客户端会卸载该插件。
            </NPopconfirm>
          </NSpace>
        </div>
      </NSpace>
    </NCard>

    <NAlert v-if="orphanAssignments.length" type="warning" title="以下分配对应的客户端插件已不可用">
      <NSpace :size="6">
        <NTag v-for="a in orphanAssignments" :key="a.id" size="small" :closable="canManage" @close="unassign(a)">
          {{ a.pluginId }}（{{ targetLabel(a) }}）
        </NTag>
      </NSpace>
    </NAlert>

    <NModal :show="assigning !== null" preset="card" :title="`分配 ${assigningName}`" style="width: 560px"
            :mask-closable="!saving" @update:show="(v: boolean) => !v && (assigning = null)">
      <TargetPicker v-model:org-node-ids="orgNodeIds" v-model:client-ids="clientIds" :disabled="saving" />
      <template #footer>
        <NSpace justify="end">
          <NButton :disabled="saving" @click="assigning = null">取消</NButton>
          <NButton type="primary" :loading="saving" @click="submitAssign">分配</NButton>
        </NSpace>
      </template>
    </NModal>
  </NSpace>
</template>
