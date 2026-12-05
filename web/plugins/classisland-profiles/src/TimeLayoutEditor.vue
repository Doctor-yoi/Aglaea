<script setup lang="ts">
import { computed, ref } from 'vue'
import {
  NButton, NCard, NCheckbox, NForm, NFormItem, NInputNumber, NModal, NSelect, NSpace, NText, NInput,
  type SelectOption,
} from 'naive-ui'

import TimeInput from './TimeInput.vue'
import {
  EmptyId, fromSeconds, newTimeLayoutItem, timeTypeLabels, toSeconds, type ProfileObject, type Subject, type TimeLayout,
  type TimeLayoutItem, type TimeType,
} from './profile'

const props = defineProps<{
  layout: TimeLayout
  readonly: boolean
  subjects: ProfileObject<Subject>[]
}>()

const typeOptions: SelectOption[] = ([0, 1, 2, 3] as TimeType[]).map((t) => ({
  value: t,
  label: timeTypeLabels[t],
  disabled: t === 3, // 行动的内容只能在客户端上编辑。
}))

const subjectOptions = computed<SelectOption[]>(() => [
  { value: EmptyId, label: '无' },
  ...props.subjects.map((s) => ({ value: s.key, label: s.content.Name || s.name })),
])

// 第几节课
const classNumbers = computed(() => {
  const map = new Map<TimeLayoutItem, number>()
  let n = 0
  for (const item of props.layout.Layouts) {
    if (item.TimeType === 0) {
      map.set(item, ++n)
    }
  }

  return map
})

const minutes = (item: TimeLayoutItem) => Math.round((toSeconds(item.EndTime) - toSeconds(item.StartTime)) / 60)
const hasRange = (item: TimeLayoutItem) => item.TimeType === 0 || item.TimeType === 1

function lastEnd() {
  const items = props.layout.Layouts.filter(hasRange)
  return items.length ? Math.max(...items.map((i) => toSeconds(i.EndTime))) : 8 * 3600
}

function add(type: TimeType, durationMinutes: number) {
  const start = lastEnd()
  const end = type === 0 || type === 1 ? start + durationMinutes * 60 : start
  props.layout.Layouts.push(newTimeLayoutItem(type, fromSeconds(start), fromSeconds(end)))
}

function remove(item: TimeLayoutItem) {
  props.layout.Layouts.splice(props.layout.Layouts.indexOf(item), 1)
}

function onTypeChange(item: TimeLayoutItem, type: TimeType) {
  item.TimeType = type
  if (!hasRange(item)) {
    item.EndTime = item.StartTime
  } else if (toSeconds(item.EndTime) <= toSeconds(item.StartTime)) {
    item.EndTime = fromSeconds(toSeconds(item.StartTime) + (type === 0 ? 40 : 10) * 60)
  }
}

// 修改开始时刻时保持时长不变
function onStartChange(item: TimeLayoutItem, start: string) {
  const length = toSeconds(item.EndTime) - toSeconds(item.StartTime)
  item.StartTime = start
  item.EndTime = hasRange(item) && length > 0 ? fromSeconds(toSeconds(start) + length) : hasRange(item) ? item.EndTime : start
}

// 快速生成
const showGenerate = ref(false)
const gen = ref({ start: '08:00:00', classMinutes: 40, breakMinutes: 10, count: 8, longBreakAfter: 4, longBreakMinutes: 120 })

function generate() {
  const g = gen.value
  const items: TimeLayoutItem[] = []
  let t = toSeconds(g.start)
  for (let i = 1; i <= g.count; i++) {
    items.push(newTimeLayoutItem(0, fromSeconds(t), fromSeconds(t + g.classMinutes * 60)))
    t += g.classMinutes * 60
    if (i < g.count) {
      const long = g.longBreakAfter > 0 && i === g.longBreakAfter
      const length = (long ? g.longBreakMinutes : g.breakMinutes) * 60
      const item = newTimeLayoutItem(1, fromSeconds(t), fromSeconds(t + length))
      if (long) {
        item.BreakName = '午休'
      }

      items.push(item)
      t += length
    }
  }

  props.layout.Layouts.splice(0, props.layout.Layouts.length, ...items)
  showGenerate.value = false
}

function sortByTime() {
  props.layout.Layouts.sort((a, b) => toSeconds(a.StartTime) - toSeconds(b.StartTime) || a.TimeType - b.TimeType)
}
</script>

<template>
  <NCard size="small" title="时间点">
    <template #header-extra>
      <NSpace v-if="!readonly" :size="6">
        <NButton size="tiny" @click="add(0, 40)">添加上课</NButton>
        <NButton size="tiny" @click="add(1, 10)">添加课间</NButton>
        <NButton size="tiny" @click="add(2, 0)">添加分割线</NButton>
        <NButton size="tiny" @click="sortByTime">按时间排序</NButton>
        <NButton size="tiny" type="primary" secondary @click="showGenerate = true">快速生成</NButton>
      </NSpace>
    </template>
    <NText depth="3" style="display: block; margin-bottom: 8px; font-size: 12px">
      时刻可以输入 8:00、0800 等，回车确认。修改开始时刻时保持时长不变。保存时按时间排序。
    </NText>
    <div style="overflow-x: auto">
    <table class="pf-table">
      <thead>
        <tr>
          <th style="width: 56px">节次</th>
          <th style="width: 96px">类型</th>
          <th style="width: 96px">开始</th>
          <th style="width: 96px">结束</th>
          <th style="width: 60px">时长</th>
          <th>名称 / 默认科目</th>
          <th style="width: 76px">默认隐藏</th>
          <th style="width: 50px" />
        </tr>
      </thead>
      <tbody>
        <tr v-for="(item, index) in layout.Layouts" :key="index">
          <td>{{ classNumbers.get(item) ? `第${classNumbers.get(item)}节` : '' }}</td>
          <td>
            <NSelect :value="item.TimeType" :options="typeOptions" size="small" :disabled="readonly || item.TimeType === 3"
                     @update:value="(v: TimeType) => onTypeChange(item, v)" />
          </td>
          <td>
            <TimeInput :model-value="item.StartTime" :readonly="readonly"
                       @update:model-value="(v: string) => onStartChange(item, v)" />
          </td>
          <td><TimeInput v-if="hasRange(item)" v-model="item.EndTime" :readonly="readonly" /></td>
          <td>
            <NText v-if="hasRange(item)" :type="minutes(item) <= 0 ? 'error' : undefined">{{ minutes(item) }} 分</NText>
          </td>
          <td>
            <NSelect v-if="item.TimeType === 0" v-model:value="item.DefaultClassId" :options="subjectOptions" size="small"
                     filterable :disabled="readonly" />
            <NInput v-else-if="item.TimeType === 1" v-model:value="item.BreakName" size="small" :readonly="readonly"
                    placeholder="课间休息" maxlength="32" />
            <NText v-else-if="item.TimeType === 3" depth="3">在客户端上编辑</NText>
          </td>
          <td style="text-align: center"><NCheckbox v-model:checked="item.IsHideDefault" :disabled="readonly" /></td>
          <td><NButton v-if="!readonly" size="tiny" quaternary type="error" @click="remove(item)">删除</NButton></td>
        </tr>
        <tr v-if="layout.Layouts.length === 0">
          <td colspan="8" class="empty">还没有时间点，可以使用“快速生成”</td>
        </tr>
      </tbody>
    </table>
    </div>

    <NModal v-model:show="showGenerate" preset="dialog" title="快速生成时间点" positive-text="生成（替换现有时间点）"
            negative-text="取消" @positive-click="generate">
      <NForm label-placement="left" label-width="auto" size="small">
        <NFormItem label="第一节开始"><TimeInput v-model="gen.start" /></NFormItem>
        <NFormItem label="每节课（分钟）"><NInputNumber v-model:value="gen.classMinutes" :min="1" :max="240" /></NFormItem>
        <NFormItem label="课间（分钟）"><NInputNumber v-model:value="gen.breakMinutes" :min="0" :max="120" /></NFormItem>
        <NFormItem label="节数"><NInputNumber v-model:value="gen.count" :min="1" :max="20" /></NFormItem>
        <NFormItem label="午休在第几节后"><NInputNumber v-model:value="gen.longBreakAfter" :min="0" :max="20" placeholder="0 表示无" /></NFormItem>
        <NFormItem label="午休（分钟）"><NInputNumber v-model:value="gen.longBreakMinutes" :min="1" :max="300" /></NFormItem>
      </NForm>
    </NModal>
  </NCard>
</template>

<style scoped>
.pf-table {
  width: 100%;
  min-width: 760px;
  border-collapse: collapse;
}

.pf-table th,
.pf-table td {
  white-space: nowrap;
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
  font-size: 13px;
}

.pf-table .empty {
  text-align: center;
  padding: 24px;
  opacity: 0.6;
}
</style>
