<script setup lang="ts">
import type { TreeDropInfo, TreeOption } from 'naive-ui'
import { SearchOutline } from '@vicons/ionicons5'

import { useOrgStore, type OrgTreeNode } from '@/stores/org'

/**
 * 组织树导航。只为显示路径返回的祖先节点不可选。
 */
const props = withDefaults(defineProps<{
  selectedId: string | null
  draggable?: boolean
  allowDrop?: (info: { dropPosition: string, node: TreeOption }) => boolean
}>(), { draggable: false, allowDrop: undefined })

const emit = defineEmits<{
  select: [id: string | null]
  drop: [info: TreeDropInfo]
}>()

const org = useOrgStore()
const search = ref('')
const expandedKeys = ref<string[]>([])

function toOption(node: OrgTreeNode): TreeOption {
  return {
    key: node.id,
    label: node.name,
    disabled: !node.accessible,
    isLeaf: node.children.length === 0,
    children: node.children.length ? node.children.map(toOption) : undefined,
  }
}

const data = computed(() => org.tree.map(toOption))

watch(() => org.loaded, (loaded) => {
  if (loaded && expandedKeys.value.length === 0) {
    expandedKeys.value = org.nodes.filter((n) => Number(n.depth) < 2 || !n.accessible).map((n) => n.id)
  }
}, { immediate: true })

// 选中的节点始终展开其祖先。
watch(() => props.selectedId, (id) => {
  const missing = org.pathOf(id).slice(0, -1).map((n) => n.id).filter((k) => !expandedKeys.value.includes(k))
  if (missing.length) {
    expandedKeys.value = [...expandedKeys.value, ...missing]
  }
}, { immediate: true })

function filter(pattern: string, option: TreeOption) {
  return String(option.label).toLowerCase().includes(pattern.trim().toLowerCase())
}
</script>

<template>
  <div class="flex min-h-0 flex-col">
    <n-input v-model:value="search" size="small" placeholder="搜索节点" clearable class="mb-3">
      <template #prefix><n-icon :component="SearchOutline" /></template>
    </n-input>
    <slot name="header" />
    <n-scrollbar class="flex-1">
      <n-tree
        v-model:expanded-keys="expandedKeys"
        :data="data"
        :selected-keys="selectedId ? [selectedId] : []"
        :pattern="search"
        :filter="filter"
        :show-irrelevant-nodes="false"
        :draggable="draggable"
        :allow-drop="allowDrop"
        block-line
        expand-on-click
        @update:selected-keys="(keys: string[]) => keys[0] && emit('select', keys[0])"
        @drop="(info: TreeDropInfo) => emit('drop', info)"
      />
    </n-scrollbar>
  </div>
</template>
