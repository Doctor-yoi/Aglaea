<script setup lang="ts">
import { computed, h, onMounted, ref } from 'vue'
import {
  NButton, NCard, NCheckbox, NCheckboxGroup, NDataTable, NDatePicker, NForm, NFormItem, NInput, NModal,
  NPopconfirm, NRadioButton, NRadioGroup, NSelect, NSpace, NSwitch, NText, NTime, NTimePicker, useMessage,
  type DataTableColumns,
} from 'naive-ui'
import { cloneJson } from 'aglaea-classisland-web'
import { getErrorMessage } from 'aglaea-web-sdk'

import {
  allDays, dayLabels, defaultContent, notificationApi, weekdays, type DayOfWeek, type NotificationSchedule,
  type SaveScheduleRequest,
} from './api'
import NotificationContentForm from './NotificationContentForm.vue'
import TargetPicker from './TargetPicker.vue'

const message = useMessage()
const schedules = ref<NotificationSchedule[]>([])
const loading = ref(false)

async function load() {
  loading.value = true
  try {
    schedules.value = await notificationApi.schedules()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

const browserTimeZone = Intl.DateTimeFormat().resolvedOptions().timeZone
const timeZoneOptions = (() => {
  const zones = typeof Intl.supportedValuesOf === 'function' ? Intl.supportedValuesOf('timeZone') : [browserTimeZone]
  return [...new Set([browserTimeZone, ...zones])].map((z) => ({ label: z, value: z }))
})()

function describe(s: NotificationSchedule) {
  if (s.recurrence === 'Once') {
    return s.runAt ? `一次：${new Date(s.runAt).toLocaleString()}` : '一次'
  }

  const days = s.daysOfWeek.length === 7
    ? '每天'
    : s.daysOfWeek.length === 5 && weekdays.every((d) => s.daysOfWeek.includes(d))
      ? '工作日'
      : allDays.filter((d) => s.daysOfWeek.includes(d)).map((d) => dayLabels[d]).join('、')
  const zone = s.timeZone === browserTimeZone ? '' : `（${s.timeZone}）`
  return `${days} ${s.timeOfDay?.slice(0, 5)}${zone}`
}

function toRequest(s: NotificationSchedule): SaveScheduleRequest {
  return {
    name: s.name,
    notification: s.notification,
    orgNodeIds: s.orgNodeIds,
    clientIds: s.clientIds,
    recurrence: s.recurrence,
    runAt: s.runAt,
    timeOfDay: s.timeOfDay,
    daysOfWeek: s.daysOfWeek,
    timeZone: s.timeZone,
    isEnabled: s.isEnabled,
  }
}

async function toggle(s: NotificationSchedule, enabled: boolean) {
  try {
    const updated = await notificationApi.updateSchedule(s.id, { ...toRequest(s), isEnabled: enabled })
    schedules.value = schedules.value.map((x) => (x.id === s.id ? updated : x))
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

async function remove(s: NotificationSchedule) {
  try {
    await notificationApi.removeSchedule(s.id)
    schedules.value = schedules.value.filter((x) => x.id !== s.id)
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

const columns: DataTableColumns<NotificationSchedule> = [
  { title: '名称', key: 'name', ellipsis: { tooltip: true } },
  { title: '计划', key: 'plan', render: describe },
  {
    title: '下次发送',
    key: 'nextRunAt',
    width: 180,
    render: (s) => !s.isEnabled
      ? h(NText, { depth: 3 }, { default: () => '已停用' })
      : s.nextRunAt
        ? h(NTime, { time: new Date(s.nextRunAt), format: 'yyyy-MM-dd HH:mm' })
        : h(NText, { depth: 3 }, { default: () => '已完成' }),
  },
  {
    title: '启用',
    key: 'isEnabled',
    width: 70,
    render: (s) => h(NSwitch, { size: 'small', value: s.isEnabled, 'onUpdate:value': (v: boolean) => toggle(s, v) }),
  },
  {
    title: '',
    key: 'actions',
    width: 130,
    render: (s) => h(NSpace, { size: 4, wrap: false }, {
      default: () => [
        h(NButton, { size: 'tiny', quaternary: true, onClick: () => openEdit(s) }, { default: () => '编辑' }),
        h(NPopconfirm, { onPositiveClick: () => remove(s) }, {
          trigger: () => h(NButton, { size: 'tiny', quaternary: true, type: 'error' }, { default: () => '删除' }),
          default: () => `删除定时通知“${s.name}”？`,
        }),
      ],
    }),
  },
]

// 编辑
const showEditor = ref(false)
const editingId = ref<string | null>(null)
const draft = ref<SaveScheduleRequest>(newDraft())
const runAtTs = ref<number | null>(null)
const timeOfDay = ref<string | null>(null)
const saving = ref(false)

function newDraft(): SaveScheduleRequest {
  return {
    name: '',
    notification: defaultContent(),
    orgNodeIds: [],
    clientIds: [],
    recurrence: 'Weekly',
    runAt: null,
    timeOfDay: null,
    daysOfWeek: [...weekdays],
    timeZone: browserTimeZone,
    isEnabled: true,
  }
}

function openCreate() {
  editingId.value = null
  draft.value = newDraft()
  runAtTs.value = Date.now() + 3600_000
  timeOfDay.value = '07:50'
  showEditor.value = true
}

function openEdit(s: NotificationSchedule) {
  editingId.value = s.id
  draft.value = cloneJson(toRequest(s))
  runAtTs.value = s.runAt ? new Date(s.runAt).getTime() : Date.now() + 3600_000
  timeOfDay.value = s.timeOfDay?.slice(0, 5) ?? '07:50'
  showEditor.value = true
}

function setDays(days: DayOfWeek[]) {
  draft.value.daysOfWeek = [...days]
}

const validation = computed(() => {
  const d = draft.value
  if (!d.name.trim()) {
    return '请填写名称'
  }

  if (d.orgNodeIds.length + d.clientIds.length === 0) {
    return '请选择发送对象'
  }

  if (!d.notification.content.trim()) {
    return '请填写通知正文'
  }

  if (d.recurrence === 'Once' && (!runAtTs.value || runAtTs.value <= Date.now())) {
    return '发送时间应晚于现在'
  }

  if (d.recurrence === 'Weekly' && (d.daysOfWeek.length === 0 || !timeOfDay.value)) {
    return '请选择每周发送的日期和时刻'
  }

  return null
})

async function save() {
  if (validation.value) {
    message.warning(validation.value)
    return
  }

  const body: SaveScheduleRequest = {
    ...draft.value,
    runAt: draft.value.recurrence === 'Once' ? new Date(runAtTs.value!).toISOString() : null,
    timeOfDay: draft.value.recurrence === 'Weekly' ? `${timeOfDay.value}:00` : null,
  }
  saving.value = true
  try {
    if (editingId.value) {
      await notificationApi.updateSchedule(editingId.value, body)
    } else {
      await notificationApi.createSchedule(body)
    }

    showEditor.value = false
    await load()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <NSpace vertical :size="12">
    <NSpace justify="space-between" align="center">
      <NText depth="3">到时发送给当时在线的客户端；服务器停机超过 10 分钟而错过的通知不会补发。</NText>
      <NButton type="primary" size="small" @click="openCreate">新建定时通知</NButton>
    </NSpace>
    <NDataTable :columns="columns" :data="schedules" :loading="loading" size="small"
                :row-key="(s: NotificationSchedule) => s.id" />

    <NModal v-model:show="showEditor" :mask-closable="false">
      <NCard :title="editingId ? '编辑定时通知' : '新建定时通知'" style="width: min(720px, 96vw)" closable
             @close="showEditor = false">
        <NForm label-placement="top">
          <NFormItem label="名称" required>
            <NInput v-model:value="draft.name" maxlength="128" placeholder="如“早读提醒”" />
          </NFormItem>
          <NFormItem label="发送时间" :show-feedback="false" style="margin-bottom: 12px">
            <NSpace vertical style="width: 100%">
              <NRadioGroup v-model:value="draft.recurrence">
                <NRadioButton value="Weekly">每周重复</NRadioButton>
                <NRadioButton value="Once">只发送一次</NRadioButton>
              </NRadioGroup>
              <NDatePicker v-if="draft.recurrence === 'Once'" v-model:value="runAtTs" type="datetime"
                           format="yyyy-MM-dd HH:mm" style="width: 260px" />
              <template v-else>
                <NSpace align="center">
                  <NCheckboxGroup v-model:value="draft.daysOfWeek">
                    <NCheckbox v-for="d in allDays" :key="d" :value="d" :label="dayLabels[d]" />
                  </NCheckboxGroup>
                  <NButton size="tiny" quaternary @click="setDays(weekdays)">工作日</NButton>
                  <NButton size="tiny" quaternary @click="setDays(allDays)">每天</NButton>
                </NSpace>
                <NSpace align="center">
                  <NTimePicker v-model:formatted-value="timeOfDay" value-format="HH:mm" format="HH:mm"
                               style="width: 120px" />
                  <NSelect v-model:value="draft.timeZone" :options="timeZoneOptions" filterable
                           style="width: 240px" />
                </NSpace>
              </template>
            </NSpace>
          </NFormItem>
          <NFormItem label="发送对象" :show-feedback="false">
            <div style="width: 100%">
              <TargetPicker v-model:org-node-ids="draft.orgNodeIds" v-model:client-ids="draft.clientIds" />
            </div>
          </NFormItem>
        </NForm>
        <NotificationContentForm v-model="draft.notification" />
        <template #footer>
          <NSpace justify="space-between" align="center">
            <NSwitch v-model:value="draft.isEnabled">
              <template #checked>启用</template>
              <template #unchecked>停用</template>
            </NSwitch>
            <NSpace>
              <NButton @click="showEditor = false">取消</NButton>
              <NButton type="primary" :loading="saving" @click="save">保存</NButton>
            </NSpace>
          </NSpace>
        </template>
      </NCard>
    </NModal>
  </NSpace>
</template>
