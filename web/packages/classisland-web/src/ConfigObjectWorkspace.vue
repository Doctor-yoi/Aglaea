<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import {
  NButton, NCard, NEmpty, NFormItem, NInput, NModal, NPopconfirm, NScrollbar, NSpace, NSpin, NText, NTime,
  useDialog, useMessage,
} from 'naive-ui'
import { getErrorMessage, useAccess } from 'aglaea-web-sdk'

import AssignmentPanel from './AssignmentPanel.vue'
import { cloneJson, configApi, CorePermissions, type ConfigContent, type ConfigKind, type ConfigObject,
  type ConfigObjectSummary } from './api'

const props = defineProps<{
  kind: ConfigKind
  /**
   * 页面标题，如“策略”。
   */
  title: string
  /**
   * 新建对象的初始内容。
   */
  createContent: () => ConfigContent
  /**
   * 载入时补全缺少的字段，使编辑器可以直接绑定。
   */
  normalize?: (content: ConfigContent) => ConfigContent
  /**
   * 保存前校验，返回错误信息或 null。
   */
  validate?: (content: ConfigContent) => string | null
  /**
   * 保存前转换内容（如去掉只用于编辑的字段）。
   */
  serialize?: (content: ConfigContent) => ConfigContent
  /**
   * 说明文字，显示在列表上方。
   */
  description?: string
  /**
   * 保存时把名称写入内容的 `Name` 字段（ClassIsland 中带名称的档案项）。
   */
  syncName?: boolean
}>()

defineSlots<{
  editor(props: { content: ConfigContent, readonly: boolean }): unknown
}>()

const message = useMessage()
const dialog = useDialog()
const { can } = useAccess()

const canWrite = computed(() => can(CorePermissions.ConfigWrite))
const items = ref<ConfigObjectSummary[]>([])
const loadingList = ref(false)
const filter = ref('')
const selectedId = ref<string | null>(null)
const current = ref<ConfigObject | null>(null)
const draftName = ref('')
const draft = ref<ConfigContent>({})
const savedSnapshot = ref('')
const loadingObject = ref(false)
const saving = ref(false)

const filtered = computed(() => {
  const q = filter.value.trim().toLowerCase()
  return q ? items.value.filter((i) => i.name.toLowerCase().includes(q)) : items.value
})

const snapshot = () => JSON.stringify([draftName.value, draft.value])
const dirty = computed(() => current.value !== null && snapshot() !== savedSnapshot.value)

async function loadList() {
  loadingList.value = true
  try {
    items.value = await configApi.list(props.kind)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loadingList.value = false
  }
}

function applyObject(obj: ConfigObject) {
  current.value = obj
  draftName.value = obj.name
  const content = structuredClone(obj.content)
  draft.value = props.normalize ? props.normalize(content) : content
  savedSnapshot.value = snapshot()
}

async function loadObject(id: string) {
  loadingObject.value = true
  try {
    applyObject(await configApi.get(id))
  } catch (error) {
    message.error(getErrorMessage(error))
    current.value = null
  } finally {
    loadingObject.value = false
  }
}

function confirmDiscard(): Promise<boolean> {
  if (!dirty.value) {
    return Promise.resolve(true)
  }

  return new Promise((resolve) => {
    dialog.warning({
      title: '放弃修改？',
      content: `“${current.value?.name}”有尚未保存的修改。`,
      positiveText: '放弃修改',
      negativeText: '继续编辑',
      onPositiveClick: () => resolve(true),
      onNegativeClick: () => resolve(false),
      onClose: () => resolve(false),
      onMaskClick: () => resolve(false),
    })
  })
}

async function select(id: string) {
  if (id === selectedId.value || !(await confirmDiscard())) {
    return
  }

  selectedId.value = id
}

watch(selectedId, (id) => {
  if (id) {
    void loadObject(id)
  } else {
    current.value = null
  }
})

onBeforeRouteLeave(() => confirmDiscard())
onMounted(loadList)

async function save() {
  if (!current.value) {
    return
  }

  const name = draftName.value.trim()
  if (!name) {
    message.warning('请填写名称')
    return
  }

  const error = props.validate?.(draft.value)
  if (error) {
    message.warning(error)
    return
  }

  saving.value = true
  try {
    let content = props.serialize ? props.serialize(cloneJson(draft.value)) : draft.value
    if (props.syncName) {
      content = { ...content, Name: name }
    }
    applyObject(await configApi.update(current.value.id, name, content))
    message.success('已保存，已分配的在线客户端将收到更新')
    await loadList()
  } catch (e) {
    message.error(getErrorMessage(e))
  } finally {
    saving.value = false
  }
}

async function remove() {
  if (!current.value) {
    return
  }

  try {
    await configApi.remove(current.value.id)
    savedSnapshot.value = snapshot()
    selectedId.value = null
    await loadList()
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

async function refreshAssignments() {
  if (!current.value) {
    return
  }

  const latest = await configApi.get(current.value.id)
  current.value = { ...current.value, assignments: latest.assignments }
}

const showCreate = ref(false)
const newName = ref('')
const creating = ref(false)

async function openCreate() {
  if (await confirmDiscard()) {
    newName.value = ''
    showCreate.value = true
  }
}

async function create() {
  const name = newName.value.trim()
  if (!name) {
    return
  }

  creating.value = true
  try {
    const content = props.createContent()
    const obj = await configApi.create(props.kind, name, props.syncName ? { ...content, Name: name } : content)
    showCreate.value = false
    await loadList()
    savedSnapshot.value = snapshot()
    selectedId.value = obj.id
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    creating.value = false
  }
}
</script>

<template>
  <div class="workspace">
    <div class="list">
      <NSpace vertical :size="8">
        <NSpace justify="space-between" align="center">
          <NText strong style="font-size: 16px">{{ title }}</NText>
          <NButton v-if="canWrite" size="small" type="primary" @click="openCreate">新建</NButton>
        </NSpace>
        <NText v-if="description" depth="3" style="font-size: 12px">{{ description }}</NText>
        <NInput v-model:value="filter" size="small" clearable placeholder="搜索" />
      </NSpace>
      <NSpin :show="loadingList" class="list-body">
        <NScrollbar style="max-height: calc(100vh - 260px)">
          <div
            v-for="item in filtered"
            :key="item.id"
            class="list-item"
            :class="{ active: item.id === selectedId }"
            @click="select(item.id)"
          >
            <div class="list-item-name">{{ item.name }}</div>
            <NText depth="3" style="font-size: 12px">
              更新于 <NTime :time="new Date(item.updatedAt)" type="relative" />
            </NText>
          </div>
          <NEmpty v-if="!loadingList && filtered.length === 0" size="small" description="暂无" style="margin-top: 24px" />
        </NScrollbar>
      </NSpin>
    </div>

    <div class="detail">
      <NSpin :show="loadingObject">
        <NEmpty v-if="!current" description="选择左侧的项目进行编辑" style="margin-top: 80px" />
        <NSpace v-else vertical :size="16">
          <NCard size="small">
            <NSpace justify="space-between" align="center" :wrap="false">
              <NFormItem label="名称" label-placement="left" :show-feedback="false" style="flex: 1">
                <NInput v-model:value="draftName" :readonly="!canWrite" maxlength="128" />
              </NFormItem>
              <NSpace v-if="canWrite" :wrap="false">
                <NPopconfirm @positive-click="remove">
                  <template #trigger>
                    <NButton type="error" secondary>删除</NButton>
                  </template>
                  删除后，已分配的客户端将不再获得此配置。确定删除吗？
                </NPopconfirm>
                <NButton type="primary" :disabled="!dirty" :loading="saving" @click="save">保存</NButton>
              </NSpace>
            </NSpace>
          </NCard>

          <slot name="editor" :content="draft" :readonly="!canWrite" />

          <NCard size="small" title="分配">
            <AssignmentPanel :object-id="current.id" :assignments="current.assignments" @changed="refreshAssignments" />
          </NCard>
        </NSpace>
      </NSpin>
    </div>

    <NModal v-model:show="showCreate" preset="dialog" :title="`新建${title}`" positive-text="创建" negative-text="取消"
            :loading="creating" @positive-click="create" @negative-click="showCreate = false">
      <NInput v-model:value="newName" placeholder="名称" maxlength="128" @keyup.enter="create" />
    </NModal>
  </div>
</template>

<style scoped>
.workspace {
  display: grid;
  grid-template-columns: 260px minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}

.list-body {
  margin-top: 8px;
}

.list-item {
  padding: 8px 10px;
  border-radius: 6px;
  cursor: pointer;
}

.list-item:hover {
  background: rgba(128, 128, 128, 0.12);
}

.list-item.active {
  background: rgba(128, 128, 128, 0.2);
}

.list-item-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

@media (max-width: 900px) {
  .workspace {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
