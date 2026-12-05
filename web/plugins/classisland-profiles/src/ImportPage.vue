<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import {
  NAlert, NButton, NCard, NCheckbox, NForm, NFormItem, NRadioButton, NRadioGroup, NSelect, NSpace, NSpin, NTag,
  NText, useDialog, useMessage, type SelectOption,
} from 'naive-ui'
import { getErrorMessage, useAccess } from 'aglaea-web-sdk'
import { cloneJson, configApi, CorePermissions } from 'aglaea-classisland-web'

import {
  alignClasses, classSlots, createProfileObject, DefaultGroupId, EmptyId, GlobalGroupId, newClassPlan, newSubject,
  normalizeClassPlan, normalizeSubject, normalizeTimeLayout, rotationLabel, useProfileObjects, weekDayLabels,
  weekDayOrder, type ClassPlanGroup,
} from './profile'
import { detectTimetable, readWorkbook, type Table, type Workbook } from './spreadsheet'

const message = useMessage()
const dialog = useDialog()
const { can } = useAccess()
const canWrite = computed(() => can(CorePermissions.ConfigWrite))

const subjects = useProfileObjects('Subject', normalizeSubject)
const layouts = useProfileObjects('TimeLayout', normalizeTimeLayout)
const groups = useProfileObjects('ClassPlanGroup', (c) => ({ Name: '', ...c }) as ClassPlanGroup)
const plans = useProfileObjects('ClassPlan', normalizeClassPlan)

async function loadProfiles() {
  await Promise.all([subjects.load(), layouts.load(), groups.load(), plans.load()])
}

onMounted(() => loadProfiles().catch((e) => message.error(getErrorMessage(e))))

// 文件
const fileInput = ref<HTMLInputElement | null>(null)
const fileName = ref('')
const workbook = ref<Workbook | null>(null)
const sheetName = ref<string | null>(null)
const reading = ref(false)
const table = computed<Table>(() => (workbook.value && sheetName.value ? workbook.value.sheets[sheetName.value] ?? [] : []))

async function onFile(e: Event) {
  const file = (e.target as HTMLInputElement).files?.[0]
  if (!file) {
    return
  }

  reading.value = true
  try {
    workbook.value = await readWorkbook(file)
    fileName.value = file.name
    sheetName.value = workbook.value.sheetNames[0] ?? null
  } catch (error) {
    message.error(`无法读取表格：${getErrorMessage(error)}`)
  } finally {
    reading.value = false
    if (fileInput.value) {
      fileInput.value.value = ''
    }
  }
}

const mode = ref<'timetable' | 'subjects'>('timetable')
const sheetOptions = computed<SelectOption[]>(() =>
  (workbook.value?.sheetNames ?? []).map((n) => ({ value: n, label: n })))
const columnCount = computed(() => Math.max(0, ...table.value.map((r) => r.length)))
const previewRows = computed(() => table.value.slice(0, 30))

// 科目
const subjectCols = ref({ name: 0, initial: -1, teacher: -1 })
const hasHeader = ref(true)
const columnOptions = computed<SelectOption[]>(() => [
  { value: -1, label: '（无）' },
  ...Array.from({ length: columnCount.value }, (_, c) => ({
    value: c,
    label: `第 ${c + 1} 列${hasHeader.value && table.value[0]?.[c] ? `：${table.value[0][c]}` : ''}`,
  })),
])

watch(table, (t) => {
  // 按表头猜测列。
  const header = t[0] ?? []
  const find = (re: RegExp) => header.findIndex((h) => re.test(h))
  const name = find(/科目|学科|课程|名称|subject|name/i)
  subjectCols.value = {
    name: name >= 0 ? name : 0,
    initial: find(/简称|缩写|initial/i),
    teacher: find(/教师|老师|teacher/i),
  }
  hasHeader.value = name >= 0
})

const subjectRows = computed(() => {
  const { name, initial, teacher } = subjectCols.value
  return table.value.slice(hasHeader.value ? 1 : 0)
    .map((r) => ({ name: r[name] ?? '', initial: initial >= 0 ? r[initial] ?? '' : '', teacher: teacher >= 0 ? r[teacher] ?? '' : '' }))
    .filter((r) => r.name)
})

// 课表
const timetable = computed(() => detectTimetable(table.value))
const target = ref({ layout: null as string | null, group: DefaultGroupId, rotation: 0, replace: true, createSubjects: true })

const layoutOptions = computed<SelectOption[]>(() =>
  layouts.items.value.map((l) => ({ value: l.key, label: `${l.content.Name || l.name}（${classSlots(l.content).length} 节）` })))
const groupOptions = computed<SelectOption[]>(() => [
  { value: DefaultGroupId, label: '默认' },
  { value: GlobalGroupId, label: '全局课表群' },
  ...groups.items.value.map((g) => ({ value: g.key, label: g.content.Name || g.name })),
])

watch(() => layouts.items.value, (items) => {
  if (!target.value.layout && items.length) {
    target.value.layout = items[0]!.key
  }
})

const selectedLayout = computed(() => layouts.items.value.find((l) => l.key === target.value.layout)?.content)
const slotCount = computed(() => classSlots(selectedLayout.value).length)

const subjectByName = computed(() => {
  const map = new Map<string, string>()
  for (const s of subjects.items.value) {
    map.set(s.content.Name, s.key)
  }

  for (const s of subjects.items.value) {
    if (s.content.Initial && !map.has(s.content.Initial)) {
      map.set(s.content.Initial, s.key)
    }
  }

  return map
})

/**
 * 识别出的课表：每个星期一列，按节次排列的科目名称。
 */
const parsedDays = computed(() => {
  const t = timetable.value
  if (!t) {
    return []
  }

  return weekDayOrder.filter((d) => t.columns.has(d)).map((day) => ({
    day,
    cells: t.rows.map((r) => table.value[r]?.[t.columns.get(day)!] ?? ''),
  }))
})

const unknownSubjects = computed(() => {
  const names = new Set<string>()
  for (const d of parsedDays.value) {
    for (const cell of d.cells) {
      if (cell && !subjectByName.value.has(cell)) {
        names.add(cell)
      }
    }
  }

  return [...names]
})

const periodCount = computed(() => timetable.value?.rows.length ?? 0)

// 导入
const importing = ref(false)

async function importSubjects() {
  importing.value = true
  let created = 0
  let updated = 0
  const failed: string[] = []
  for (const row of subjectRows.value) {
    const existing = subjects.items.value.find((s) => s.content.Name === row.name)
    try {
      if (existing) {
        const content = {
          ...existing.content,
          ...(row.initial ? { Initial: row.initial } : {}),
          ...(row.teacher ? { TeacherName: row.teacher } : {}),
        }
        await configApi.update(existing.id, existing.name, content)
        updated++
      } else {
        await createProfileObject('Subject', row.name, {
          ...newSubject(row.name),
          ...(row.initial ? { Initial: row.initial } : {}),
          TeacherName: row.teacher,
        })
        created++
      }
    } catch (error) {
      failed.push(`${row.name}：${getErrorMessage(error)}`)
    }
  }

  importing.value = false
  report(`新建 ${created} 个科目，更新 ${updated} 个`, failed)
  await subjects.load()
}

async function importTimetable() {
  const layoutKey = target.value.layout
  const layout = selectedLayout.value
  if (!layoutKey || !layout) {
    message.warning('请选择时间表')
    return
  }

  if (unknownSubjects.value.length && !target.value.createSubjects) {
    message.warning(`有 ${unknownSubjects.value.length} 个科目不存在，请勾选“自动创建”或先导入科目`)
    return
  }

  importing.value = true
  const failed: string[] = []
  const keys = new Map(subjectByName.value)
  try {
    for (const name of unknownSubjects.value) {
      const obj = await createProfileObject('Subject', name, newSubject(name))
      keys.set(name, obj.key)
    }
  } catch (error) {
    importing.value = false
    message.error(`创建科目失败：${getErrorMessage(error)}`)
    return
  }

  const { group, rotation, replace } = target.value
  let created = 0
  let updated = 0
  for (const { day, cells } of parsedDays.value) {
    const existing = replace
      ? plans.items.value.find((p) => p.content.TimeLayoutId === layoutKey
        && p.content.AssociatedGroup.toLowerCase() === group
        && p.content.TimeRule.WeekDay === day
        && p.content.TimeRule.WeekCountDiv === rotation)
      : undefined
    const plan = existing
      ? cloneJson(existing.content)
      : newClassPlan('', layoutKey, day, group, rotation, 2)
    if (!existing) {
      plan.Name = rotation ? `${weekDayLabels[day]}（${rotationLabel(plan.TimeRule)}）` : weekDayLabels[day]!
    }

    alignClasses(plan, layout)
    plan.Classes.forEach((info, i) => {
      const cell = cells[i] ?? ''
      info.SubjectId = cell ? keys.get(cell) ?? EmptyId : EmptyId
    })
    try {
      if (existing) {
        await configApi.update(existing.id, existing.name, plan)
        updated++
      } else {
        await createProfileObject('ClassPlan', plan.Name, plan)
        created++
      }
    } catch (error) {
      failed.push(`${weekDayLabels[day]}：${getErrorMessage(error)}`)
    }
  }

  importing.value = false
  report(`新建 ${created} 个课表，更新 ${updated} 个${unknownSubjects.value.length ? `，新建 ${unknownSubjects.value.length} 个科目` : ''}。到“课表”页面分配给班级后生效。`, failed)
  await loadProfiles()
}

function report(summary: string, failed: string[]) {
  if (failed.length) {
    dialog.error({ title: '部分内容未能导入', content: `${summary}\n\n${failed.join('\n')}` })
  } else {
    dialog.success({ title: '导入完成', content: summary, positiveText: '好' })
  }
}
</script>

<template>
  <NSpace vertical :size="16" style="max-width: 1100px">
    <NAlert v-if="!canWrite" type="warning" :bordered="false">导入需要在根节点上拥有“分配集控配置”权限。</NAlert>

    <NCard size="small" title="选择表格">
      <NSpace align="center">
        <input ref="fileInput" type="file" accept=".xlsx,.xls,.csv,.ods" style="display: none" @change="onFile">
        <NButton :loading="reading" :disabled="!canWrite" @click="fileInput?.click()">选择文件</NButton>
        <NText v-if="fileName">{{ fileName }}</NText>
        <NText v-else depth="3">支持 Excel（.xlsx、.xls）、CSV 与 ODS，文件只在浏览器中读取。</NText>
        <NSelect v-if="sheetOptions.length > 1" v-model:value="sheetName" :options="sheetOptions" size="small"
                 style="width: 180px" />
      </NSpace>
    </NCard>

    <template v-if="workbook">
      <NCard size="small" title="导入内容">
        <NRadioGroup v-model:value="mode" style="margin-bottom: 12px">
          <NRadioButton value="timetable">课表</NRadioButton>
          <NRadioButton value="subjects">科目</NRadioButton>
        </NRadioGroup>

        <template v-if="mode === 'subjects'">
          <NForm label-placement="left" label-width="auto" size="small" inline>
            <NFormItem label="名称列"><NSelect v-model:value="subjectCols.name" :options="columnOptions.slice(1)" style="width: 180px" /></NFormItem>
            <NFormItem label="简称列"><NSelect v-model:value="subjectCols.initial" :options="columnOptions" style="width: 180px" /></NFormItem>
            <NFormItem label="教师列"><NSelect v-model:value="subjectCols.teacher" :options="columnOptions" style="width: 180px" /></NFormItem>
            <NFormItem><NCheckbox v-model:checked="hasHeader">首行是表头</NCheckbox></NFormItem>
          </NForm>
          <NSpace justify="space-between" align="center">
            <NText depth="3">识别到 {{ subjectRows.length }} 个科目，同名科目会被更新。</NText>
            <NButton type="primary" :disabled="!subjectRows.length || !canWrite" :loading="importing" @click="importSubjects">
              导入科目
            </NButton>
          </NSpace>
        </template>

        <template v-else>
          <NAlert v-if="!timetable" type="warning" :bordered="false">
            没有识别到课表。表格应有一行星期表头（如“周一 周二 …”），其下每行为一节课，格子中为科目名称或简称。
          </NAlert>
          <template v-else>
            <NForm label-placement="left" label-width="auto" size="small">
              <NFormItem label="时间表">
                <NSelect v-model:value="target.layout" :options="layoutOptions" style="width: 260px" placeholder="请先创建时间表" />
                <NText v-if="selectedLayout && slotCount !== periodCount" type="warning" style="margin-left: 12px">
                  表格有 {{ periodCount }} 节课，时间表有 {{ slotCount }} 节，{{ periodCount > slotCount ? '多出的节次将被忽略' : '不足的节次留空' }}
                </NText>
              </NFormItem>
              <NFormItem label="课表群"><NSelect v-model:value="target.group" :options="groupOptions" style="width: 260px" /></NFormItem>
              <NFormItem label="轮换">
                <NRadioGroup v-model:value="target.rotation">
                  <NRadioButton :value="0">每周</NRadioButton>
                  <NRadioButton :value="1">单周</NRadioButton>
                  <NRadioButton :value="2">双周</NRadioButton>
                </NRadioGroup>
              </NFormItem>
              <NFormItem label="选项">
                <NSpace vertical>
                  <NCheckbox v-model:checked="target.replace">覆盖同一课表群、时间表、星期与轮换的已有课表</NCheckbox>
                  <NCheckbox v-model:checked="target.createSubjects">自动创建不存在的科目</NCheckbox>
                </NSpace>
              </NFormItem>
            </NForm>
            <NSpace v-if="unknownSubjects.length" align="center" style="margin-bottom: 12px" :size="4">
              <NText depth="3">不存在的科目：</NText>
              <NTag v-for="s in unknownSubjects" :key="s" size="small" type="warning" :bordered="false">{{ s }}</NTag>
            </NSpace>
            <table class="preview mapped">
              <thead>
                <tr>
                  <th>节次</th>
                  <th v-for="d in parsedDays" :key="d.day">{{ weekDayLabels[d.day] }}</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(_, i) in periodCount" :key="i" :class="{ ignored: selectedLayout && i >= slotCount }">
                  <td>第{{ i + 1 }}节</td>
                  <td v-for="d in parsedDays" :key="d.day" :class="{ unknown: d.cells[i] && !subjectByName.has(d.cells[i]!) }">
                    {{ d.cells[i] || '—' }}
                  </td>
                </tr>
              </tbody>
            </table>
            <NSpace justify="end" style="margin-top: 12px">
              <NButton type="primary" :disabled="!target.layout || !canWrite" :loading="importing" @click="importTimetable">
                导入 {{ parsedDays.length }} 个课表
              </NButton>
            </NSpace>
          </template>
        </template>
      </NCard>

      <NCard size="small" :title="`表格预览${table.length > 30 ? '（前 30 行）' : ''}`">
        <NSpin :show="reading">
          <div style="overflow-x: auto">
            <table class="preview">
              <tbody>
                <tr v-for="(r, i) in previewRows" :key="i" :class="{ header: timetable && i === timetable.headerRow }">
                  <td v-for="c in columnCount" :key="c">{{ r[c - 1] }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </NSpin>
      </NCard>
    </template>
  </NSpace>
</template>

<style scoped>
.preview {
  border-collapse: collapse;
  font-size: 12px;
  min-width: 100%;
}

.preview td,
.preview th {
  border: 1px solid rgba(128, 128, 128, 0.22);
  padding: 4px 8px;
  white-space: nowrap;
  text-align: left;
}

.preview tr.header td {
  font-weight: 600;
  background: rgba(99, 226, 183, 0.1);
}

.preview.mapped td.unknown {
  color: #f0a020;
}

.preview.mapped tr.ignored {
  opacity: 0.4;
  text-decoration: line-through;
}
</style>
