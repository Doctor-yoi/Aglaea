<script setup lang="ts">
import type { DropdownOption, TreeDropInfo, TreeOption } from 'naive-ui'
import { AddOutline, EllipsisHorizontal, SearchOutline } from '@vicons/ionicons5'

import type { OrgNodeDto } from '@/api/components'
import { DeleteOrgNode, MoveOrgNode } from '@/api/services/Organization'
import OrgNodeSelect from '@/components/OrgNodeSelect.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { getOrgKindLabel, useOrgStore, type OrgTreeNode } from '@/stores/org'
import { getErrorMessage } from '@/utils/errors'
import EnrollmentCodesPanel from './EnrollmentCodesPanel.vue'
import OrgNodeFormModal from './OrgNodeFormModal.vue'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const dialog = useDialog()
const org = useOrgStore()
const { can } = useAccess()

const search = ref('')
const expandedKeys = ref<string[]>([])

const selectedId = computed(() => {
  const id = typeof route.query.node === 'string' ? route.query.node : null
  if (id && org.byId.get(id)?.accessible) {
    return id
  }

  return org.nodes.find((n) => n.accessible)?.id ?? null
})
const selected = computed(() => selectedId.value ? org.byId.get(selectedId.value) ?? null : null)
const selectedPath = computed(() => org.pathOf(selectedId.value))
const parentOfSelected = computed(() => selected.value?.parentId ? org.byId.get(selected.value.parentId) ?? null : null)

const canEdit = computed(() => !!selected.value && can(Permissions.OrgManage, selected.value.id))
// 移动、删除需要在父节点上拥有管理组织架构的权限。
const canMoveOrDelete = computed(() => !!parentOfSelected.value && can(Permissions.OrgManage, parentOfSelected.value.id))

function select(id: string) {
  void router.replace({ query: { ...route.query, node: id } })
}

function toTreeOption(node: OrgTreeNode): TreeOption {
  return {
    key: node.id,
    label: node.name,
    disabled: !node.accessible,
    isLeaf: node.children.length === 0,
    children: node.children.length ? node.children.map(toTreeOption) : undefined,
  }
}

const treeData = computed(() => org.tree.map(toTreeOption))

watch(() => org.loaded, (loaded) => {
  if (loaded && expandedKeys.value.length === 0) {
    expandedKeys.value = org.nodes.filter((n) => Number(n.depth) < 2 || !n.accessible).map((n) => n.id)
  }
}, { immediate: true })

// 选中的节点始终展开其祖先。
watch(selectedPath, (path) => {
  const missing = path.slice(0, -1).map((n) => n.id).filter((id) => !expandedKeys.value.includes(id))
  if (missing.length) {
    expandedKeys.value = [...expandedKeys.value, ...missing]
  }
})

function filterNode(pattern: string, option: TreeOption) {
  return String(option.label).toLowerCase().includes(pattern.trim().toLowerCase())
}

// 拖拽移动
function allowDrop({ dropPosition, node }: { dropPosition: string, node: TreeOption }) {
  const target = dropPosition === 'inside' ? String(node.key) : org.byId.get(String(node.key))?.parentId
  return !!target && can(Permissions.OrgManage, target)
}

function onDrop({ node, dragNode, dropPosition }: TreeDropInfo) {
  const dragged = org.byId.get(String(dragNode.key))
  const targetId = dropPosition === 'inside' ? String(node.key) : org.byId.get(String(node.key))?.parentId
  if (!dragged || !targetId || targetId === dragged.parentId) {
    return
  }

  if (!dragged.parentId || !can(Permissions.OrgManage, dragged.parentId)) {
    message.warning('没有移动此节点的权限')
    return
  }

  confirmMove(dragged, targetId)
}

function confirmMove(node: OrgNodeDto, parentId: string) {
  const target = org.byId.get(parentId)
  dialog.info({
    title: '移动节点',
    content: `将「${node.name}」移动到「${org.displayPath(target?.id)}」下？`,
    positiveText: '移动',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await MoveOrgNode({ pathParams: { id: node.id }, data: { parentId } })
        await org.load(true)
        select(node.id)
      } catch (error) {
        message.error(getErrorMessage(error))
        return false
      }
    },
  })
}

// 节点操作
const showForm = ref(false)
const formNode = ref<OrgNodeDto | null>(null)
const formParent = ref<OrgNodeDto | null>(null)
const showMove = ref(false)
const moveTarget = ref<string | null>(null)

function openCreate(parent: OrgNodeDto) {
  formNode.value = null
  formParent.value = parent
  showForm.value = true
}

function openEdit(node: OrgNodeDto) {
  formNode.value = node
  formParent.value = null
  showForm.value = true
}

async function onSaved(node: OrgNodeDto) {
  await org.load(true)
  select(node.id)
}

function remove(node: OrgNodeDto) {
  dialog.warning({
    title: `删除「${node.name}」`,
    content: '节点必须没有子节点、客户端和授权。',
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await DeleteOrgNode({ pathParams: { id: node.id } })
        const parentId = node.parentId
        await org.load(true)
        if (parentId) {
          select(parentId)
        }
      } catch (error) {
        message.error(getErrorMessage(error))
        return false
      }
    },
  })
}

const moreOptions = computed<DropdownOption[]>(() => [
  { label: '编辑', key: 'edit', disabled: !canEdit.value },
  { label: '移动到…', key: 'move', disabled: !canMoveOrDelete.value },
  { type: 'divider', key: 'd' },
  { label: '删除', key: 'delete', disabled: !canMoveOrDelete.value, props: { class: 'text-danger!' } },
])

function onMore(key: string) {
  const node = selected.value
  if (!node) {
    return
  }

  if (key === 'edit') {
    openEdit(node)
  } else if (key === 'move') {
    moveTarget.value = null
    showMove.value = true
  } else if (key === 'delete') {
    remove(node)
  }
}

function submitMove() {
  if (selected.value && moveTarget.value) {
    showMove.value = false
    confirmMove(selected.value, moveTarget.value)
  }
}

// 详情标签页
const tabs = computed(() => {
  const node = selected.value
  if (!node) {
    return []
  }

  return [
    { key: 'enrollment', label: '注册码', visible: can(Permissions.EnrollmentManage, node.id) },
  ].filter((t) => t.visible)
})

const activeTab = computed({
  get: () => {
    const key = typeof route.query.tab === 'string' ? route.query.tab : null
    return tabs.value.find((t) => t.key === key)?.key ?? tabs.value[0]?.key
  },
  set: (tab: string | undefined) => void router.replace({ query: { ...route.query, tab } }),
})
</script>

<template>
  <div class="flex h-[calc(100vh-3.5rem-3rem)] min-h-[480px] gap-6">
    <aside class="flex w-64 shrink-0 flex-col">
      <div class="mb-3 flex items-center gap-2">
        <n-input v-model:value="search" size="small" placeholder="搜索" clearable>
          <template #prefix><n-icon :component="SearchOutline" /></template>
        </n-input>
      </div>
      <n-scrollbar class="flex-1">
        <n-tree
          v-model:expanded-keys="expandedKeys"
          :data="treeData"
          :selected-keys="selectedId ? [selectedId] : []"
          :pattern="search"
          :filter="filterNode"
          :show-irrelevant-nodes="false"
          :allow-drop="allowDrop"
          draggable
          block-line
          expand-on-click
          @update:selected-keys="(keys: string[]) => keys[0] && select(keys[0])"
          @drop="onDrop"
        />
      </n-scrollbar>
    </aside>

    <section v-if="selected" class="min-w-0 flex-1">
      <n-breadcrumb v-if="selectedPath.length > 1" class="mb-1 text-xs">
        <n-breadcrumb-item v-for="n in selectedPath.slice(0, -1)" :key="n.id" :clickable="n.accessible" @click="n.accessible && select(n.id)">
          {{ n.name }}
        </n-breadcrumb-item>
      </n-breadcrumb>
      <div class="mb-5 flex items-center gap-3">
        <h1 class="min-w-0 truncate text-lg font-semibold">{{ selected.name }}</h1>
        <n-tag size="small" :bordered="false">{{ getOrgKindLabel(selected.kind) }}</n-tag>
        <div class="ml-auto flex items-center gap-2">
          <n-button v-if="canEdit" size="small" @click="openCreate(selected)">
            <template #icon><n-icon :component="AddOutline" /></template>
            添加子节点
          </n-button>
          <n-dropdown v-if="canEdit || canMoveOrDelete" trigger="click" :options="moreOptions" placement="bottom-end" @select="onMore">
            <n-button size="small" quaternary aria-label="更多操作">
              <template #icon><n-icon :component="EllipsisHorizontal" /></template>
            </n-button>
          </n-dropdown>
        </div>
      </div>

      <n-tabs v-if="tabs.length" v-model:value="activeTab" type="line" size="small" animated>
        <n-tab-pane v-for="tab in tabs" :key="tab.key" :name="tab.key" :tab="tab.label" display-directive="if">
          <div class="pt-2">
            <EnrollmentCodesPanel v-if="tab.key === 'enrollment'" :node-id="selected.id" />
          </div>
        </n-tab-pane>
      </n-tabs>
    </section>
    <n-empty v-else-if="org.loaded" class="m-auto" description="没有可管理的节点" />

    <OrgNodeFormModal v-model:show="showForm" :node="formNode" :parent="formParent" @saved="onSaved" />

    <n-modal v-model:show="showMove" preset="card" :title="`移动「${selected?.name}」`" class="max-w-md">
      <OrgNodeSelect
        v-model:value="moveTarget"
        :exclude-subtree="selected?.id"
        :selectable="(n) => can(Permissions.OrgManage, n.id) && n.id !== selected?.parentId"
        placeholder="目标父节点"
      />
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showMove = false">取消</n-button>
          <n-button type="primary" :disabled="!moveTarget" @click="submitMove">移动</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>
