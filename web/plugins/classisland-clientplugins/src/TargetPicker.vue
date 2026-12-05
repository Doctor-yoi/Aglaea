<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { NFormItem, NSelect, NTreeSelect, type SelectOption } from 'naive-ui'
import { getErrorMessage, useAccess, useOrg } from 'aglaea-web-sdk'
import { clientApi, clientLabel, orgTreeOptions, type ClientInfo } from 'aglaea-classisland-web'

import { ClientPluginPermissions } from './api'

defineProps<{ disabled?: boolean }>()
const orgNodeIds = defineModel<string[]>('orgNodeIds', { required: true })
const clientIds = defineModel<string[]>('clientIds', { required: true })

const { nodes, displayPath } = useOrg()
const { can } = useAccess()

const treeOptions = computed(() => orgTreeOptions(nodes.value, (n) => !can(ClientPluginPermissions.Manage, n.id)))

const known = ref(new Map<string, ClientInfo>())
const searchResults = ref<ClientInfo[]>([])
const searching = ref(false)
const searchError = ref<string | null>(null)

function toOption(c: ClientInfo): SelectOption {
  return {
    value: c.id,
    label: `${clientLabel(c)}（${displayPath(c.orgNodeId)}）`,
    disabled: !can(ClientPluginPermissions.Manage, c.orgNodeId),
  }
}

// 已选中的客户端也要出现在选项中，否则只显示 ID。
const clientOptions = computed(() => {
  const ids = new Set(searchResults.value.map((c) => c.id))
  const selected = clientIds.value.flatMap((id) => {
    const c = known.value.get(id)
    return c && !ids.has(id) ? [c] : []
  })
  return [...selected, ...searchResults.value].map(toOption)
})

async function search(query: string) {
  searching.value = true
  searchError.value = null
  try {
    const page = await clientApi.search(query)
    page.items.forEach((c) => known.value.set(c.id, c))
    searchResults.value = page.items
  } catch (error) {
    searchError.value = getErrorMessage(error)
  } finally {
    searching.value = false
  }
}

watch(clientIds, async (ids) => {
  for (const id of ids.filter((i) => !known.value.has(i))) {
    try {
      known.value.set(id, await clientApi.get(id))
    } catch {
      // 客户端已删除或无权查看：显示 ID。
    }
  }
}, { immediate: true })
</script>

<template>
  <div>
    <NFormItem label="节点" :show-feedback="false" style="margin-bottom: 12px">
      <NTreeSelect
        v-model:value="orgNodeIds"
        :options="treeOptions"
        :disabled="disabled"
        multiple
        checkable
        :cascade="false"
        default-expand-all
        filterable
        clearable
        placeholder="选择节点（对其下所有客户端生效）"
      />
    </NFormItem>
    <NFormItem label="客户端" :feedback="searchError ?? undefined" :validation-status="searchError ? 'error' : undefined">
      <NSelect
        v-model:value="clientIds"
        :options="clientOptions"
        :loading="searching"
        :disabled="disabled"
        multiple
        filterable
        remote
        clearable
        placeholder="搜索并添加单独的客户端"
        @search="search"
        @focus="searchResults.length || search('')"
      />
    </NFormItem>
  </div>
</template>
