<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import {
  NAlert, NButton, NCheckbox, NCheckboxGroup, NEmpty, NForm, NFormItem, NInput, NModal, NRadioButton, NRadioGroup,
  NSelect, NSpace, NSpin, NSwitch, NText, NTreeSelect, useDialog, useMessage, type SelectOption,
} from 'naive-ui'
import { getErrorMessage, useAccess, useOrg } from 'aglaea-web-sdk'
import { configApi, CorePermissions, orgTreeOptions } from 'aglaea-classisland-web'

import ClassPlanGrid from './ClassPlanGrid.vue'
import ObjectAssignmentModal from './ObjectAssignmentModal.vue'
import {
  alignClasses, classSlots, createProfileObject, DefaultGroupId, GlobalGroupId, newClassPlan, normalizeClassPlan,
  normalizeSubject, normalizeTimeLayout, rotationLabel, useProfileObjects, weekDayLabels, weekDayOrder, type ClassPlan,
  type ClassPlanGroup, type ProfileObject,
} from './profile'

const message = useMessage()
const dialog = useDialog()
const { can } = useAccess()
const { nodes } = useOrg()
const canWrite = computed(() => can(CorePermissions.ConfigWrite))

const subjects = useProfileObjects('Subject', normalizeSubject)
const layouts = useProfileObjects('TimeLayout', normalizeTimeLayout)
const groups = useProfileObjects('ClassPlanGroup', (c) => ({ Name: '', ...c }) as ClassPlanGroup)
const plans = useProfileObjects('ClassPlan', normalizeClassPlan)
const loading = computed(() => [subjects, layouts, groups, plans].some((x) => x.loading.value))

const snapshots = ref(new Map<string, string>())
const layoutByKey = computed(() => new Map(layouts.items.value.map((l) => [l.key, l.content])))

function takeSnapshots() {
  for (const plan of plans.items.value) {
    alignClasses(plan.content, layoutByKey.value.get(plan.content.TimeLayoutId))
  }

  snapshots.value = new Map(plans.items.value.map((p) => [p.id, JSON.stringify([p.name, p.content])]))
}

async function loadAll() {
  try {
    await Promise.all([subjects.load(), layouts.load(), groups.load(), plans.load()])
    takeSnapshots()
    if (!selectedLayout.value || !layoutByKey.value.has(selectedLayout.value)) {
      selectedLayout.value = layouts.items.value[0]?.key ?? null
    }
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

onMounted(loadAll)

const dirtyIds = computed(() => new Set(plans.items.value
  .filter((p) => snapshots.value.get(p.id) !== JSON.stringify([p.name, p.content]))
  .map((p) => p.id)))

// 筛选
const selectedGroup = ref(DefaultGroupId)
const selectedLayout = ref<string | null>(null)

const groupOptions = computed<SelectOption[]>(() => [
  { value: DefaultGroupId, label: '默认' },
  { value: GlobalGroupId, label: '全局课表群' },
  ...groups.items.value.map((g) => ({ value: g.key, label: g.content.Name || g.name })),
])
const groupLabel = (key: string) => groupOptions.value.find((o) => o.value === key)?.label as string ?? '未知课表群'
const layoutOptions = computed<SelectOption[]>(() =>
  layouts.items.value.map((l) => ({ value: l.key, label: l.content.Name || l.name })))

const sortKey = (p: ProfileObject<ClassPlan>) =>
  weekDayOrder.indexOf(p.content.TimeRule.WeekDay) * 10 + p.content.TimeRule.WeekCountDiv

const visiblePlans = computed(() => plans.items.value
  .filter((p) => p.content.AssociatedGroup.toLowerCase() === selectedGroup.value
    && p.content.TimeLayoutId === selectedLayout.value)
  .sort((a, b) => sortKey(a) - sortKey(b) || a.name.localeCompare(b.name, 'zh-CN')))
const otherCount = computed(() => plans.items.value.length - visiblePlans.value.length)
const slots = computed(() => classSlots(layoutByKey.value.get(selectedLayout.value ?? '')))

// 新建
const showCreate = ref(false)
const createForm = ref({ days: [1, 2, 3, 4, 5] as number[], rotation: 0 as 0 | 1 | 2 | 3 })
const creating = ref(false)

const dayOptions = weekDayOrder.map((d) => ({ value: d, label: weekDayLabels[d]! }))

async function create() {
  if (!selectedLayout.value) {
    return
  }

  const { days, rotation } = createForm.value
  // rotation：0 每周，1 单周，2 双周，3 单双周各一个。
  const divs = rotation === 3 ? [1, 2] : [rotation]
  creating.value = true
  try {
    for (const day of weekDayOrder.filter((d) => days.includes(d))) {
      for (const div of divs) {
        const plan = newClassPlan('', selectedLayout.value, day, selectedGroup.value, div, 2)
        plan.Name = div ? `${weekDayLabels[day]}（${rotationLabel(plan.TimeRule)}）` : weekDayLabels[day]!
        alignClasses(plan, layoutByKey.value.get(selectedLayout.value))
        await createProfileObject('ClassPlan', plan.Name, plan)
      }
    }

    showCreate.value = false
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    creating.value = false
    await reloadPlans()
  }
}

async function reloadPlans() {
  // 保留未保存的修改。
  const pending = new Map(plans.items.value.filter((p) => dirtyIds.value.has(p.id)).map((p) => [p.id, p]))
  await plans.load()
  takeSnapshots()
  plans.items.value = plans.items.value.map((p) => pending.get(p.id) ?? p)
}

// 设置
const editing = ref<ProfileObject<ClassPlan> | null>(null)
const editForm = ref({ name: '', weekDay: 1, rotation: '0', enabled: true, group: DefaultGroupId, layout: '' })

const rotationOptions: SelectOption[] = [
  { value: '0', label: '每周' },
  { value: '1/2', label: '单周' },
  { value: '2/2', label: '双周' },
  ...[1, 2, 3].map((n) => ({ value: `${n}/3`, label: `三周轮换第 ${n} 周` })),
  ...[1, 2, 3, 4].map((n) => ({ value: `${n}/4`, label: `四周轮换第 ${n} 周` })),
]

function openEdit(plan: ProfileObject<ClassPlan>) {
  const rule = plan.content.TimeRule
  editing.value = plan
  editForm.value = {
    name: plan.name,
    weekDay: rule.WeekDay,
    rotation: rule.WeekCountDiv ? `${rule.WeekCountDiv}/${rule.WeekCountDivTotal}` : '0',
    enabled: plan.content.IsEnabled,
    group: plan.content.AssociatedGroup.toLowerCase(),
    layout: plan.content.TimeLayoutId,
  }
}

function applyEdit() {
  const plan = editing.value
  if (!plan) {
    return
  }

  const f = editForm.value
  if (!f.name.trim()) {
    message.warning('请填写名称')
    return false
  }

  const [div = 0, total = 2] = f.rotation === '0' ? [0, 2] : f.rotation.split('/').map(Number)
  plan.name = f.name.trim()
  plan.content.Name = plan.name
  plan.content.TimeRule = { WeekDay: f.weekDay, WeekCountDiv: div, WeekCountDivTotal: total }
  plan.content.IsEnabled = f.enabled
  plan.content.AssociatedGroup = f.group
  if (plan.content.TimeLayoutId !== f.layout) {
    plan.content.TimeLayoutId = f.layout
    alignClasses(plan.content, layoutByKey.value.get(f.layout))
  }

  editing.value = null
  return true
}

// 删除
function remove(plan: ProfileObject<ClassPlan>) {
  dialog.warning({
    title: '删除课表',
    content: `删除“${plan.name}”后，已分配的客户端将不再获得这个课表。`,
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await configApi.remove(plan.id)
        plans.items.value = plans.items.value.filter((p) => p.id !== plan.id)
        snapshots.value.delete(plan.id)
      } catch (error) {
        message.error(getErrorMessage(error))
      }
    },
  })
}

// 分配
const assigning = ref<ProfileObject<ClassPlan> | null>(null)
const showAssign = ref(false)

function openAssign(plan: ProfileObject<ClassPlan>) {
  assigning.value = plan
  showAssign.value = true
}

const showAssignAll = ref(false)
const assignTarget = ref<string | null>(null)
const assigningAll = ref(false)
const treeOptions = computed(() => orgTreeOptions(nodes.value, (n) => !can(CorePermissions.ConfigWrite, n.id)))

async function assignAll() {
  if (!assignTarget.value) {
    return false
  }

  assigningAll.value = true
  let assigned = 0
  const failed: string[] = []
  for (const plan of visiblePlans.value) {
    try {
      await configApi.assign(plan.id, 'OrgNode', assignTarget.value)
      assigned++
    } catch (error) {
      // 已经分配过的跳过。
      if ((error as { code?: string }).code !== 'classisland_assignment_exists') {
        failed.push(`${plan.name}：${getErrorMessage(error)}`)
      }
    }
  }

  assigningAll.value = false
  showAssignAll.value = false
  if (failed.length) {
    dialog.error({ title: '部分课表未能分配', content: failed.join('\n') })
  } else {
    message.success(`已分配 ${assigned} 个课表，用到的时间表与科目会一并下发`)
  }

  return true
}

// 保存
const saving = ref(false)

async function save() {
  saving.value = true
  const failed: string[] = []
  for (const plan of plans.items.value.filter((p) => dirtyIds.value.has(p.id))) {
    try {
      await configApi.update(plan.id, plan.name, { ...plan.content, Name: plan.name })
    } catch (error) {
      failed.push(`${plan.name}：${getErrorMessage(error)}`)
    }
  }

  saving.value = false
  if (failed.length) {
    dialog.error({ title: '部分课表未能保存', content: failed.join('\n') })
  } else {
    message.success('已保存，已分配的在线客户端将收到更新')
  }

  await reloadPlans()
}

async function discard() {
  await plans.load()
  takeSnapshots()
}

function confirmDiscard(): Promise<boolean> {
  if (!dirtyIds.value.size) {
    return Promise.resolve(true)
  }

  return new Promise((resolve) => dialog.warning({
    title: '放弃修改？',
    content: `有 ${dirtyIds.value.size} 个课表尚未保存。`,
    positiveText: '放弃修改',
    negativeText: '继续编辑',
    onPositiveClick: () => resolve(true),
    onNegativeClick: () => resolve(false),
    onClose: () => resolve(false),
    onMaskClick: () => resolve(false),
  }))
}

onBeforeRouteLeave(() => confirmDiscard())

watch(selectedLayout, (key) => {
  if (key) {
    for (const plan of visiblePlans.value) {
      alignClasses(plan.content, layoutByKey.value.get(key))
    }
  }
})
</script>

<template>
  <NSpin :show="loading">
    <NSpace vertical :size="12">
      <NSpace justify="space-between" align="center">
        <NSpace align="center">
          <NText>课表群</NText>
          <NSelect v-model:value="selectedGroup" :options="groupOptions" size="small" style="width: 160px" />
          <NText>时间表</NText>
          <NSelect v-model:value="selectedLayout" :options="layoutOptions" size="small" style="width: 200px"
                   placeholder="请先创建时间表" />
          <NText v-if="otherCount" depth="3" style="font-size: 12px">另有 {{ otherCount }} 个课表属于其他课表群或时间表</NText>
        </NSpace>
        <NSpace>
          <NButton v-if="canWrite" size="small" :disabled="!selectedLayout" @click="showCreate = true">新建课表</NButton>
          <NButton size="small" :disabled="!visiblePlans.length" @click="showAssignAll = true">分配本组课表</NButton>
          <template v-if="canWrite">
            <NButton size="small" :disabled="!dirtyIds.size" @click="discard">撤销修改</NButton>
            <NButton size="small" type="primary" :disabled="!dirtyIds.size" :loading="saving" @click="save">
              保存{{ dirtyIds.size ? `（${dirtyIds.size}）` : '' }}
            </NButton>
          </template>
        </NSpace>
      </NSpace>

      <NAlert v-if="!loading && !layouts.items.value.length" type="warning" :bordered="false">
        课表需要关联时间表，请先在“时间表”中创建。
      </NAlert>
      <NEmpty v-else-if="!visiblePlans.length" description="这个课表群和时间表下还没有课表" style="margin: 48px 0">
        <template #extra>
          <NButton v-if="canWrite" size="small" type="primary" @click="showCreate = true">新建一周的课表</NButton>
        </template>
      </NEmpty>
      <template v-else>
        <NText depth="3" style="font-size: 12px">
          点击格子后直接输入科目名称或简称，回车确认并移到下一节；方向键移动，Delete 清空；可以从表格软件复制一块粘贴进来。
        </NText>
        <ClassPlanGrid :plans="visiblePlans" :slots="slots" :subjects="subjects.items.value" :readonly="!canWrite"
                       :dirty-ids="dirtyIds" @edit="openEdit" @assign="openAssign" @remove="remove" />
      </template>
    </NSpace>

    <NModal v-model:show="showCreate" preset="dialog" title="新建课表" positive-text="创建" negative-text="取消"
            :loading="creating" @positive-click="create().then(() => true)">
      <NForm label-placement="top" size="small">
        <NFormItem label="星期">
          <NCheckboxGroup v-model:value="createForm.days">
            <NCheckbox v-for="d in dayOptions" :key="d.value" :value="d.value" :label="d.label" />
          </NCheckboxGroup>
        </NFormItem>
        <NFormItem label="轮换">
          <NRadioGroup v-model:value="createForm.rotation">
            <NRadioButton :value="0">每周</NRadioButton>
            <NRadioButton :value="1">单周</NRadioButton>
            <NRadioButton :value="2">双周</NRadioButton>
            <NRadioButton :value="3">单双周各一个</NRadioButton>
          </NRadioGroup>
        </NFormItem>
        <NText depth="3">
          将在“{{ groupLabel(selectedGroup) }}”中为每个选中的星期创建课表，使用当前时间表。
        </NText>
      </NForm>
    </NModal>

    <NModal :show="editing !== null" preset="dialog" title="课表设置" positive-text="确定" negative-text="取消"
            @update:show="(v: boolean) => !v && (editing = null)" @positive-click="applyEdit"
            @negative-click="editing = null">
      <NForm label-placement="left" label-width="auto" size="small">
        <NFormItem label="名称"><NInput v-model:value="editForm.name" maxlength="128" /></NFormItem>
        <NFormItem label="星期">
          <NSelect v-model:value="editForm.weekDay" :options="dayOptions" />
        </NFormItem>
        <NFormItem label="轮换"><NSelect v-model:value="editForm.rotation" :options="rotationOptions" /></NFormItem>
        <NFormItem label="课表群"><NSelect v-model:value="editForm.group" :options="groupOptions" /></NFormItem>
        <NFormItem label="时间表"><NSelect v-model:value="editForm.layout" :options="layoutOptions" /></NFormItem>
        <NFormItem label="启用"><NSwitch v-model:value="editForm.enabled" /></NFormItem>
      </NForm>
      <NText depth="3" style="font-size: 12px">确定后需要点击“保存”才会生效。</NText>
    </NModal>

    <ObjectAssignmentModal v-model:show="showAssign" :object-id="assigning?.id ?? null"
                           :title="`分配课表：${assigning?.name ?? ''}`" />

    <NModal v-model:show="showAssignAll" preset="dialog" title="分配本组课表" positive-text="分配" negative-text="取消"
            :loading="assigningAll" @positive-click="assignAll">
      <NText depth="3" style="display: block; margin-bottom: 8px">
        把当前显示的 {{ visiblePlans.length }} 个课表分配给节点，用到的时间表与科目会随课表一并下发。
        分配给单个客户端请使用列菜单中的“分配”。
      </NText>
      <NTreeSelect v-model:value="assignTarget" :options="treeOptions" default-expand-all filterable
                   placeholder="选择节点" />
    </NModal>
  </NSpin>
</template>
