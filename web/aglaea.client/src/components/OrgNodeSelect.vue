<script setup lang="ts">
import type { TreeSelectOption } from 'naive-ui'

import { useOrgStore, type OrgTreeNode } from '@/stores/org'

const props = withDefaults(defineProps<{
  /**
   * 可选的节点。返回 false 的节点显示为禁用。默认只允许当前用户有授权的节点。
   */
  selectable?: (node: OrgTreeNode) => boolean
  /**
   * 隐藏此节点及其子树（如移动节点时不能选择自身）。
   */
  excludeSubtree?: string | null
  placeholder?: string
  clearable?: boolean
  size?: 'small' | 'medium' | 'large'
}>(), {
  selectable: undefined,
  excludeSubtree: null,
  placeholder: '选择节点',
  clearable: false,
  size: 'medium',
})

const value = defineModel<string | null>('value', { default: null })
const org = useOrgStore()

function toOption(node: OrgTreeNode): TreeSelectOption | null {
  if (node.id === props.excludeSubtree) {
    return null
  }

  const children = node.children.map(toOption).filter((o): o is TreeSelectOption => o != null)
  return {
    key: node.id,
    label: node.name,
    disabled: !node.accessible || (props.selectable ? !props.selectable(node) : false),
    children: children.length ? children : undefined,
  }
}

const options = computed(() => org.tree.map(toOption).filter((o): o is TreeSelectOption => o != null))
const expandedKeys = computed(() => org.nodes.filter((n) => Number(n.depth) < 2).map((n) => n.id))
</script>

<template>
  <n-tree-select
    v-model:value="value"
    :options="options"
    :default-expanded-keys="expandedKeys"
    :placeholder="placeholder"
    :clearable="clearable"
    :size="size"
    filterable
    :consistent-menu-width="false"
  />
</template>
