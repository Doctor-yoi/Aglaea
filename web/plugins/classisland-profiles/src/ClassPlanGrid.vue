<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { NButton, NDropdown, NText, useMessage, useThemeVars, type DropdownOption } from 'naive-ui'

import {
  EmptyId, ruleLabel, shortTime, type ClassPlan, type ProfileObject, type Subject, type TimeLayoutItem,
} from './profile'

/**
 * 按周网格编辑课表：每列是一个课表，每行是时间表中的一节课。
 *
 * 键盘：方向键 / Tab 移动；直接输入科目名称或简称开始录入，回车确认并移到下一节；
 * Delete 清空；Ctrl+C / Ctrl+V 复制粘贴（可以从表格软件粘贴一整块）。
 */
const props = defineProps<{
  plans: ProfileObject<ClassPlan>[]
  slots: TimeLayoutItem[]
  subjects: ProfileObject<Subject>[]
  readonly: boolean
  dirtyIds: Set<string>
}>()

const emit = defineEmits<{
  edit: [plan: ProfileObject<ClassPlan>]
  assign: [plan: ProfileObject<ClassPlan>]
  remove: [plan: ProfileObject<ClassPlan>]
}>()

const message = useMessage()
const theme = useThemeVars()

const subjectByKey = computed(() => new Map(props.subjects.map((s) => [s.key, s.content])))

function subjectName(key: string | undefined) {
  if (!key || key === EmptyId) {
    return ''
  }

  return subjectByKey.value.get(key)?.Name ?? '（已删除）'
}

/**
 * 按名称、简称查找科目：完全匹配优先，其次前缀匹配，再次包含。
 */
function matchSubjects(query: string) {
  const q = query.trim().toLowerCase()
  if (!q) {
    return props.subjects
  }

  const score = (s: Subject) => {
    const name = s.Name.toLowerCase()
    const initial = s.Initial.toLowerCase()
    if (name === q || initial === q) return 0
    if (name.startsWith(q) || initial.startsWith(q)) return 1
    if (name.includes(q)) return 2
    return -1
  }

  return props.subjects
    .map((s) => ({ s, rank: score(s.content) }))
    .filter((x) => x.rank >= 0)
    .sort((a, b) => a.rank - b.rank || a.s.content.Name.length - b.s.content.Name.length)
    .map((x) => x.s)
}

function resolveSubject(text: string): string | null {
  const t = text.trim()
  if (!t || t === '-' || t === '—') {
    return EmptyId
  }

  const exact = props.subjects.find((s) => s.content.Name === t)
    ?? props.subjects.find((s) => s.content.Initial === t && t.length > 0)
  return exact?.key ?? null
}

// 选中与移动
// 网格中始终只有一个输入框，覆盖在选中的格子上并保持焦点：未录入时透明，只处理方向键等；
// 一旦有字符输入（包括输入法组字）就进入录入状态。这样中文输入法可以正常工作，按键也不会丢失。
const uid = Math.random().toString(36).slice(2, 8)
const row = ref(0)
const col = ref(0)
const active = ref(false)
const inputRef = ref<HTMLInputElement | null>(null)

function focusInput() {
  active.value = true
  inputRef.value?.focus({ preventScroll: true })
}

function select(r: number, c: number) {
  row.value = Math.max(0, Math.min(r, props.slots.length - 1))
  col.value = Math.max(0, Math.min(c, props.plans.length - 1))
  void nextTick(() => {
    document.querySelector<HTMLElement>(`[data-grid-cell="${uid}-${row.value}-${col.value}"]`)
      ?.scrollIntoView({ block: 'nearest', inline: 'nearest' })
  })
}


function setSubject(r: number, c: number, key: string) {
  const plan = props.plans[c]
  const info = plan?.content.Classes[r]
  if (info && !props.readonly) {
    info.SubjectId = key
  }
}

// 录入
const editing = ref(false)
const query = ref('')
const highlighted = ref(0)
const suggestions = computed(() => matchSubjects(query.value).slice(0, 8))

function startEdit() {
  if (props.readonly || !props.plans.length || !props.slots.length) {
    return
  }

  editing.value = true
  highlighted.value = 0
  focusInput()
}

function stopEdit() {
  editing.value = false
  query.value = ''
}

function commit(key?: string, move: 'down' | 'right' | 'none' = 'down') {
  const chosen = key ?? (query.value.trim() === '' ? EmptyId : suggestions.value[highlighted.value]?.key)
  if (!chosen) {
    message.warning(`没有名为“${query.value}”的科目`)
    return
  }

  setSubject(row.value, col.value, chosen)
  stopEdit()
  if (move === 'down') {
    if (row.value < props.slots.length - 1) {
      select(row.value + 1, col.value)
    } else if (col.value < props.plans.length - 1) {
      select(0, col.value + 1)
    }
  } else if (move === 'right') {
    select(row.value, col.value + 1)
  }
}

function onEditKey(e: KeyboardEvent) {
  switch (e.key) {
    case 'ArrowDown':
      highlighted.value = Math.min(highlighted.value + 1, suggestions.value.length - 1)
      break
    case 'ArrowUp':
      highlighted.value = Math.max(highlighted.value - 1, 0)
      break
    case 'Enter':
      commit()
      break
    case 'Tab':
      commit(undefined, e.shiftKey ? 'none' : 'right')
      break
    case 'Escape':
      stopEdit()
      break
    default:
      return
  }

  e.preventDefault()
}

function onNavigateKey(e: KeyboardEvent) {
  switch (e.key) {
    case 'ArrowDown':
      select(row.value + 1, col.value)
      break
    case 'ArrowUp':
      select(row.value - 1, col.value)
      break
    case 'ArrowLeft':
      select(row.value, col.value - 1)
      break
    case 'ArrowRight':
      select(row.value, col.value + 1)
      break
    case 'Tab':
      select(row.value, col.value + (e.shiftKey ? -1 : 1))
      break
    case 'Enter':
    case 'F2':
      startEdit()
      break
    case 'Delete':
    case 'Backspace':
      setSubject(row.value, col.value, EmptyId)
      break
    default:
      // 其余按键交给输入框，产生输入时进入录入状态。
      return
  }

  e.preventDefault()
}

function onKey(e: KeyboardEvent) {
  if (e.isComposing || !props.plans.length || !props.slots.length) {
    return
  }

  if (editing.value) {
    onEditKey(e)
  } else {
    onNavigateKey(e)
  }
}

function onInput() {
  highlighted.value = 0
  if (!editing.value) {
    if (props.readonly) {
      query.value = ''
    } else {
      editing.value = true
    }
  }
}

function onCompositionStart() {
  if (!editing.value && !props.readonly) {
    editing.value = true
    highlighted.value = 0
  }
}

function onBlur() {
  stopEdit()
  active.value = false
}

function onCopy(e: ClipboardEvent) {
  if (editing.value) {
    return
  }

  const key = props.plans[col.value]?.content.Classes[row.value]?.SubjectId
  e.clipboardData?.setData('text/plain', subjectName(key))
  e.preventDefault()
}

function onPaste(e: ClipboardEvent) {
  if (editing.value) {
    return
  }

  e.preventDefault()
  if (props.readonly) {
    return
  }

  const text = e.clipboardData?.getData('text/plain') ?? ''
  const lines = text.replace(/\r/g, '').replace(/\n$/, '').split('\n').map((l) => l.split('\t'))
  const unknown = new Set<string>()
  lines.forEach((cells, dr) => cells.forEach((cell, dc) => {
    const r = row.value + dr
    const c = col.value + dc
    if (r >= props.slots.length || c >= props.plans.length) {
      return
    }

    const key = resolveSubject(cell)
    if (key === null) {
      unknown.add(cell.trim())
    } else {
      setSubject(r, c, key)
    }
  }))

  if (unknown.size) {
    message.warning(`以下科目不存在，已跳过：${[...unknown].join('、')}`)
  }
}

function onCellClick(r: number, c: number) {
  if (row.value === r && col.value === c && active.value && !editing.value) {
    startEdit()
    return
  }

  stopEdit()
  select(r, c)
  // 立即聚焦，使点击后马上输入的字符不会丢失。
  focusInput()
}

// 列菜单
const columnMenu: DropdownOption[] = [
  { key: 'edit', label: '设置' },
  { key: 'assign', label: '分配' },
  { type: 'divider', key: 'd' },
  { key: 'remove', label: '删除', props: { style: 'color: #e88080' } },
]

function onColumnMenu(key: string, plan: ProfileObject<ClassPlan>) {
  if (key === 'edit') emit('edit', plan)
  else if (key === 'assign') emit('assign', plan)
  else if (key === 'remove') emit('remove', plan)
}

// 统计每列的课时数
function filledCount(plan: ProfileObject<ClassPlan>) {
  return plan.content.Classes.filter((c) => c.SubjectId && c.SubjectId !== EmptyId).length
}
</script>

<template>
  <div class="wrapper">
    <div
      class="plan-grid"
      :class="{ focused: active }"
      :style="{ gridTemplateColumns: `112px repeat(${plans.length}, minmax(96px, 1fr))` }"
    >
      <div class="corner" />
      <div v-for="(plan, c) in plans" :key="plan.id" class="col-head" :class="{ dirty: dirtyIds.has(plan.id) }">
        <div class="col-title">
          <span>{{ ruleLabel(plan.content.TimeRule) }}</span>
          <NDropdown trigger="click" :options="readonly ? columnMenu.filter((o) => o.key === 'assign') : columnMenu"
                     @select="(k: string) => onColumnMenu(k, plan)">
            <NButton size="tiny" quaternary @click.stop>⋯</NButton>
          </NDropdown>
        </div>
        <NText depth="3" class="col-sub">
          {{ plan.name }}<template v-if="!plan.content.IsEnabled">（已停用）</template> · {{ filledCount(plan) }} 节
        </NText>
        <span v-if="c === col" class="col-marker" />
      </div>

      <template v-for="(slot, r) in slots" :key="r">
        <div class="row-head" :class="{ current: r === row }">
          <div>第{{ r + 1 }}节</div>
          <NText depth="3" style="font-size: 11px">{{ shortTime(slot.StartTime) }}-{{ shortTime(slot.EndTime) }}</NText>
        </div>
        <div
          v-for="(plan, c) in plans"
          :key="plan.id"
          class="cell"
          :class="{
            selected: r === row && c === col,
            covered: editing && r === row && c === col,
            empty: !subjectName(plan.content.Classes[r]?.SubjectId),
          }"
          :data-grid-cell="`${uid}-${r}-${c}`"
          @mousedown.prevent="onCellClick(r, c)"
        >
          {{ subjectName(plan.content.Classes[r]?.SubjectId) || '—' }}
        </div>
      </template>

      <div
        v-if="plans.length && slots.length"
        class="editor"
        :class="{ editing }"
        :style="{ gridRow: row + 2, gridColumn: col + 2 }"
      >
        <input
          ref="inputRef"
          v-model="query"
          class="cell-input"
          :readonly="readonly"
          :placeholder="editing ? '科目名称或简称' : ''"
          aria-label="录入科目"
          @keydown="onKey"
          @input="onInput"
          @compositionstart="onCompositionStart"
          @blur="onBlur"
          @copy="onCopy"
          @paste="onPaste"
        >
        <div v-if="editing && suggestions.length" class="suggestions" :style="{ background: theme.popoverColor }">
          <div
            v-for="(s, i) in suggestions"
            :key="s.key"
            class="suggestion"
            :class="{ active: i === highlighted }"
            @mousedown.prevent="commit(s.key)"
          >
            {{ s.content.Name }}<span v-if="s.content.Initial" class="initial">{{ s.content.Initial }}</span>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.wrapper {
  overflow-x: auto;
  padding-bottom: 180px;
  margin-bottom: -180px;
}

.plan-grid {
  position: relative;
  display: grid;
  border: 1px solid rgba(128, 128, 128, 0.25);
  border-radius: 6px;
  outline: none;
  width: max-content;
  min-width: 100%;
}

.plan-grid.focused {
  box-shadow: 0 0 0 2px rgba(99, 226, 183, 0.35);
}

.corner,
.col-head,
.row-head,
.cell {
  border-right: 1px solid rgba(128, 128, 128, 0.18);
  border-bottom: 1px solid rgba(128, 128, 128, 0.18);
}

.col-head {
  position: relative;
  padding: 6px 8px;
}

.col-head.dirty {
  box-shadow: inset 0 3px 0 #f0a020;
}

.col-title {
  display: flex;
  justify-content: space-between;
  align-items: center;
  font-weight: 500;
}

.col-sub {
  font-size: 11px;
  display: block;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.col-marker {
  position: absolute;
  left: 0;
  right: 0;
  bottom: -1px;
  height: 2px;
  background: #63e2b7;
}

.row-head {
  padding: 4px 8px;
  font-size: 13px;
}

.row-head.current {
  box-shadow: inset 2px 0 0 #63e2b7;
}

.cell {
  position: relative;
  padding: 0 8px;
  min-height: 40px;
  display: flex;
  align-items: center;
  cursor: cell;
  user-select: none;
}

.cell.empty {
  opacity: 0.45;
}

.cell.selected {
  outline: 2px solid #63e2b7;
  outline-offset: -2px;
  opacity: 1;
}

.cell.covered {
  color: transparent;
}

/* 绝对定位的网格子项不参与自动排布，按 grid-row/grid-column 覆盖在选中的格子上。 */
.editor {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  padding: 0 8px;
  pointer-events: none;
}

.editor input {
  opacity: 0;
}

.editor.editing input {
  opacity: 1;
  pointer-events: auto;
}

.editor .suggestions {
  pointer-events: auto;
}

.cell-input {
  width: 100%;
  border: none;
  outline: none;
  background: transparent;
  color: inherit;
  font: inherit;
}

.suggestions {
  position: absolute;
  top: 100%;
  left: -2px;
  z-index: 10;
  min-width: 160px;
  border: 1px solid rgba(128, 128, 128, 0.35);
  border-radius: 6px;
  box-shadow: 0 6px 16px rgba(0, 0, 0, 0.3);
  padding: 4px;
}

.suggestion {
  padding: 4px 8px;
  border-radius: 4px;
  cursor: pointer;
  display: flex;
  justify-content: space-between;
  gap: 12px;
}

.suggestion.active {
  background: rgba(99, 226, 183, 0.18);
}

.initial {
  opacity: 0.55;
}
</style>
