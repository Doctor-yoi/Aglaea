<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import {
  NAlert, NButton, NCheckbox, NInput, NModal, NPopconfirm, NSpace, NSpin, NText, useDialog, useMessage,
} from 'naive-ui'
import { getErrorMessage, useAccess } from 'aglaea-web-sdk'
import { configApi, CorePermissions } from 'aglaea-classisland-web'

import ObjectAssignmentModal from './ObjectAssignmentModal.vue'
import { createProfileObject, newSubject, normalizeSubject, useProfileObjects, type Subject } from './profile'

interface Row {
  uid: number
  id: string | null
  data: Subject
  original: string | null
  deleted: boolean
}

const message = useMessage()
const dialog = useDialog()
const { can } = useAccess()
const canWrite = computed(() => can(CorePermissions.ConfigWrite))

const { items, loading, load } = useProfileObjects('Subject', normalizeSubject)
const rows = ref<Row[]>([])
const filter = ref('')
let uid = 0

function reset() {
  rows.value = items.value
    .map((o) => ({ uid: ++uid, id: o.id, data: o.content, original: JSON.stringify(o.content), deleted: false }))
    .sort((a, b) => a.data.Name.localeCompare(b.data.Name, 'zh-CN'))
}

async function reload() {
  try {
    await load()
    reset()
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

onMounted(reload)

const isDirty = (r: Row) => r.deleted ? r.id !== null : r.original === null
  ? r.data.Name.trim() !== ''
  : JSON.stringify(r.data) !== r.original
const changes = computed(() => rows.value.filter(isDirty).length)

const visible = computed(() => {
  const q = filter.value.trim().toLowerCase()
  return q
    ? rows.value.filter((r) => [r.data.Name, r.data.Initial, r.data.TeacherName].some((v) => v.toLowerCase().includes(q)))
    : rows.value
})

const duplicates = computed(() => {
  const seen = new Map<string, number>()
  for (const r of rows.value) {
    const name = r.data.Name.trim()
    if (name && !r.deleted) {
      seen.set(name, (seen.get(name) ?? 0) + 1)
    }
  }

  return new Set([...seen].filter(([, n]) => n > 1).map(([name]) => name))
})

function addRow() {
  filter.value = ''
  rows.value.push({ uid: ++uid, id: null, data: newSubject(), original: null, deleted: false })
}

function removeRow(r: Row) {
  if (r.id === null) {
    rows.value = rows.value.filter((x) => x !== r)
  } else {
    r.deleted = !r.deleted
  }
}

function onNameInput(r: Row, value: string) {
  // 新科目的简称默认取名称的第一个字。
  if (r.original === null && (r.data.Initial === '' || r.data.Initial === r.data.Name.slice(0, 1))) {
    r.data.Initial = value.slice(0, 1)
  }

  r.data.Name = value
}

// 批量粘贴
const showPaste = ref(false)
const pasteText = ref('')

function applyPaste() {
  let added = 0
  let updated = 0
  for (const line of pasteText.value.split(/\r?\n/)) {
    const [name = '', initial, teacher] = line.split(/\t|,|，/).map((s) => s.trim())
    if (!name) {
      continue
    }

    const existing = rows.value.find((r) => !r.deleted && r.data.Name === name)
    if (existing) {
      if (initial) existing.data.Initial = initial
      if (teacher !== undefined) existing.data.TeacherName = teacher
      updated++
    } else {
      rows.value.push({
        uid: ++uid,
        id: null,
        data: { ...newSubject(name), ...(initial ? { Initial: initial } : {}), TeacherName: teacher ?? '' },
        original: null,
        deleted: false,
      })
      added++
    }
  }

  showPaste.value = false
  pasteText.value = ''
  message.info(`新增 ${added} 个，更新 ${updated} 个，保存后生效`)
}

// 保存
const saving = ref(false)

async function save() {
  if (duplicates.value.size) {
    message.warning(`科目名称重复：${[...duplicates.value].join('、')}`)
    return
  }

  saving.value = true
  const failed: string[] = []
  for (const r of rows.value.filter(isDirty)) {
    const name = r.data.Name.trim() || '未命名科目'
    try {
      if (r.deleted && r.id) {
        await configApi.remove(r.id)
      } else if (r.id === null) {
        await createProfileObject('Subject', name, { ...r.data, Name: name })
      } else {
        await configApi.update(r.id, name, { ...r.data, Name: name })
      }
    } catch (error) {
      failed.push(`${name}：${getErrorMessage(error)}`)
    }
  }

  saving.value = false
  if (failed.length) {
    dialog.error({ title: '部分科目未能保存', content: failed.join('\n') })
  } else {
    message.success('已保存')
  }

  await reload()
}

function confirmDiscard(): Promise<boolean> {
  if (!changes.value) {
    return Promise.resolve(true)
  }

  return new Promise((resolve) => dialog.warning({
    title: '放弃修改？',
    content: `有 ${changes.value} 处尚未保存的修改。`,
    positiveText: '放弃修改',
    negativeText: '继续编辑',
    onPositiveClick: () => resolve(true),
    onNegativeClick: () => resolve(false),
    onClose: () => resolve(false),
    onMaskClick: () => resolve(false),
  }))
}

onBeforeRouteLeave(() => confirmDiscard())

// 分配
const assigning = ref<Row | null>(null)
const showAssign = ref(false)

function openAssign(r: Row) {
  assigning.value = r
  showAssign.value = true
}
</script>

<template>
  <NSpace vertical :size="12">
    <NAlert type="info" :bordered="false">
      课表用到的科目会随课表自动下发，一般不需要单独分配。修改科目名称后，引用它的课表会显示新名称。
    </NAlert>
    <NSpace justify="space-between" align="center">
      <NSpace align="center">
        <NInput v-model:value="filter" size="small" clearable placeholder="搜索科目、简称、教师" style="width: 220px" />
        <NText depth="3">共 {{ rows.filter((r) => !r.deleted).length }} 个</NText>
      </NSpace>
      <NSpace v-if="canWrite">
        <NButton size="small" @click="addRow">添加</NButton>
        <NButton size="small" @click="showPaste = true">批量粘贴</NButton>
        <NButton size="small" :disabled="!changes" @click="reset">撤销修改</NButton>
        <NButton size="small" type="primary" :disabled="!changes" :loading="saving" @click="save">
          保存{{ changes ? `（${changes}）` : '' }}
        </NButton>
      </NSpace>
    </NSpace>

    <NSpin :show="loading">
      <table class="pf-table">
        <thead>
          <tr>
            <th style="width: 32%">名称</th>
            <th style="width: 12%">简称</th>
            <th>教师</th>
            <th style="width: 70px">户外课</th>
            <th style="width: 120px" />
          </tr>
        </thead>
        <tbody>
          <tr v-for="r in visible" :key="r.uid" :class="{ deleted: r.deleted, dirty: isDirty(r) && !r.deleted }">
            <td>
              <NInput :value="r.data.Name" size="small" :readonly="!canWrite || r.deleted" maxlength="128"
                      :status="duplicates.has(r.data.Name.trim()) ? 'error' : undefined"
                      placeholder="科目名称" @update:value="(v: string) => onNameInput(r, v)" />
            </td>
            <td><NInput v-model:value="r.data.Initial" size="small" :readonly="!canWrite || r.deleted" maxlength="4" /></td>
            <td><NInput v-model:value="r.data.TeacherName" size="small" :readonly="!canWrite || r.deleted" maxlength="64" /></td>
            <td style="text-align: center">
              <NCheckbox v-model:checked="r.data.IsOutDoor" :disabled="!canWrite || r.deleted" />
            </td>
            <td>
              <NSpace :size="4" :wrap="false">
                <NButton v-if="r.id && !r.deleted" size="tiny" quaternary @click="openAssign(r)">分配</NButton>
                <NButton v-if="canWrite" size="tiny" quaternary :type="r.deleted ? 'default' : 'error'" @click="removeRow(r)">
                  {{ r.deleted ? '恢复' : '删除' }}
                </NButton>
              </NSpace>
            </td>
          </tr>
          <tr v-if="!loading && visible.length === 0">
            <td colspan="5" class="empty">暂无科目</td>
          </tr>
        </tbody>
      </table>
    </NSpin>

    <NModal v-model:show="showPaste" preset="dialog" title="批量粘贴科目" positive-text="添加" negative-text="取消"
            style="width: 520px" @positive-click="applyPaste">
      <NText depth="3" style="display: block; margin-bottom: 8px">
        每行一个科目：名称、简称、教师，用 Tab（从表格复制）或逗号分隔，简称和教师可以省略。同名科目会被更新。
      </NText>
      <NInput v-model:value="pasteText" type="textarea" :autosize="{ minRows: 8, maxRows: 16 }"
              placeholder="语文	语	张老师&#10;数学	数&#10;英语" />
    </NModal>

    <ObjectAssignmentModal v-model:show="showAssign" :object-id="assigning?.id ?? null"
                           :title="`分配科目：${assigning?.data.Name ?? ''}`" />
  </NSpace>
</template>

<style scoped>
.pf-table {
  width: 100%;
  min-width: 640px;
  border-collapse: collapse;
}

.pf-table th {
  text-align: left;
  font-weight: 500;
  font-size: 13px;
  padding: 6px 4px;
  opacity: 0.7;
}

.pf-table td {
  padding: 3px 4px;
}

.pf-table tr.dirty td:first-child {
  box-shadow: inset 3px 0 0 #f0a020;
}

.pf-table tr.deleted {
  opacity: 0.45;
  text-decoration: line-through;
}

.pf-table .empty {
  text-align: center;
  padding: 24px;
  opacity: 0.6;
}
</style>
