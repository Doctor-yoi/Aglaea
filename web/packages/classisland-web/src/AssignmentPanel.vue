<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import {
  NButton, NEmpty, NList, NListItem, NPopconfirm, NRadioButton, NRadioGroup, NSelect, NSpace, NTag, NText,
  NTreeSelect, useMessage, type SelectOption, type TreeSelectOption,
} from 'naive-ui'
import { getErrorMessage, useAccess, useOrg } from 'aglaea-web-sdk'

import {
  clientApi, clientLabel, configApi, CorePermissions, type ClientInfo, type ConfigAssignment, type ConfigTargetType,
} from './api'

const props = defineProps<{
  objectId: string
  assignments: ConfigAssignment[]
}>()

const emit = defineEmits<{
  changed: []
}>()

const message = useMessage()
const { nodes, displayPath } = useOrg()
const { can } = useAccess()

// 客户端名称缓存：分配列表中只有客户端 ID。
const clients = ref(new Map<string, ClientInfo>())

watch(() => props.assignments, async (assignments) => {
  const missing = assignments
    .filter((a) => a.targetType === 'Client' && !clients.value.has(a.targetId))
    .map((a) => a.targetId)
  for (const id of missing) {
    try {
      clients.value.set(id, await clientApi.get(id))
    } catch {
      // 没有查看客户端的权限或客户端已删除：显示 ID。
    }
  }
}, { immediate: true })

function targetLabel(a: ConfigAssignment) {
  if (a.targetType === 'OrgNode') {
    return displayPath(a.targetId) || a.targetId
  }

  const client = clients.value.get(a.targetId)
  return client ? `${clientLabel(client)}（${displayPath(client.orgNodeId)}）` : a.targetId
}

function canChange(a: ConfigAssignment) {
  if (a.targetType === 'OrgNode') {
    return can(CorePermissions.ConfigWrite, a.targetId)
  }

  const client = clients.value.get(a.targetId)
  return client ? can(CorePermissions.ConfigWrite, client.orgNodeId) : false
}

const targetType = ref<ConfigTargetType>('OrgNode')
const targetId = ref<string | null>(null)
const adding = ref(false)

const treeOptions = computed<TreeSelectOption[]>(() => {
  const byParent = new Map<string | null, TreeSelectOption[]>()
  for (const node of nodes.value) {
    const option: TreeSelectOption = {
      key: node.id,
      label: node.name,
      disabled: !node.accessible || !can(CorePermissions.ConfigWrite, node.id),
    }
    byParent.set(node.parentId, [...(byParent.get(node.parentId) ?? []), option])
  }

  const attach = (option: TreeSelectOption): TreeSelectOption => {
    const children = byParent.get(option.key as string)
    return children ? { ...option, children: children.map(attach) } : option
  }

  return (byParent.get(null) ?? []).map(attach)
})

const clientOptions = ref<SelectOption[]>([])
const searchingClients = ref(false)

async function searchClients(query: string) {
  searchingClients.value = true
  try {
    const page = await clientApi.search(query)
    for (const client of page.items) {
      clients.value.set(client.id, client)
    }

    clientOptions.value = page.items.map((c) => ({
      value: c.id,
      label: `${clientLabel(c)}（${displayPath(c.orgNodeId)}）`,
      disabled: !can(CorePermissions.ConfigWrite, c.orgNodeId),
    }))
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    searchingClients.value = false
  }
}

watch(targetType, (type) => {
  targetId.value = null
  if (type === 'Client' && clientOptions.value.length === 0) {
    void searchClients('')
  }
})

async function add() {
  if (!targetId.value) {
    return
  }

  adding.value = true
  try {
    await configApi.assign(props.objectId, targetType.value, targetId.value)
    targetId.value = null
    emit('changed')
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    adding.value = false
  }
}

async function remove(a: ConfigAssignment) {
  try {
    await configApi.unassign(a.id)
    emit('changed')
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}
</script>

<template>
  <div>
    <NList v-if="assignments.length" bordered size="small">
      <NListItem v-for="a in assignments" :key="a.id">
        <NSpace align="center" :size="8">
          <NTag size="small" :type="a.targetType === 'OrgNode' ? 'info' : 'success'" :bordered="false">
            {{ a.targetType === 'OrgNode' ? '节点' : '客户端' }}
          </NTag>
          <NText>{{ targetLabel(a) }}</NText>
        </NSpace>
        <template #suffix>
          <NPopconfirm v-if="canChange(a)" @positive-click="remove(a)">
            <template #trigger>
              <NButton size="tiny" quaternary type="error">取消分配</NButton>
            </template>
            取消分配后，相关客户端将不再获得此配置。
          </NPopconfirm>
        </template>
      </NListItem>
    </NList>
    <NEmpty v-else size="small" description="尚未分配，客户端不会获得此配置" />

    <NSpace class="assign-row" align="center" :wrap="false">
      <NRadioGroup v-model:value="targetType" size="small">
        <NRadioButton value="OrgNode">节点</NRadioButton>
        <NRadioButton value="Client">客户端</NRadioButton>
      </NRadioGroup>
      <NTreeSelect
        v-if="targetType === 'OrgNode'"
        v-model:value="targetId"
        :options="treeOptions"
        default-expand-all
        filterable
        size="small"
        placeholder="选择节点（对其下所有客户端生效）"
        style="min-width: 260px"
      />
      <NSelect
        v-else
        v-model:value="targetId"
        :options="clientOptions"
        :loading="searchingClients"
        filterable
        remote
        clearable
        size="small"
        placeholder="搜索已批准的客户端"
        style="min-width: 260px"
        @search="searchClients"
      />
      <NButton size="small" type="primary" :disabled="!targetId" :loading="adding" @click="add">分配</NButton>
    </NSpace>
  </div>
</template>

<style scoped>
.assign-row {
  margin-top: 12px;
}
</style>
