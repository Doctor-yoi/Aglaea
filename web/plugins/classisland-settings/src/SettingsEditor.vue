<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import {
  NAlert, NButton, NCard, NCollapse, NCollapseItem, NDatePicker, NInput, NInputNumber, NRadioButton, NRadioGroup,
  NSelect, NSpace, NText, useMessage,
} from 'naive-ui'
import type { ConfigContent } from 'aglaea-classisland-web'

import { dateToSetting, defaultLabel, knownKeys, settingGroups, settingToDate, type SettingField } from './settings'

const props = defineProps<{
  content: ConfigContent
  readonly: boolean
}>()

const message = useMessage()

function set(key: string, value: unknown) {
  if (value === null || value === undefined || value === '') {
    delete props.content[key]
  } else {
    props.content[key] = value
  }
}

// 单选按钮的值不能为 null，用字符串表示三种状态。
function toChoice(value: unknown) {
  return value === true ? 'on' : value === false ? 'off' : 'default'
}

function fromChoice(choice: string) {
  return choice === 'on' ? true : choice === 'off' ? false : null
}

function numberValue(field: SettingField) {
  const value = props.content[field.key]
  return typeof value === 'number' ? value : null
}

function selectValue(field: SettingField) {
  const value = props.content[field.key]
  return typeof value === 'number' ? value : null
}

function stringValue(field: SettingField) {
  const value = props.content[field.key]
  return typeof value === 'string' ? value : ''
}

const configuredCount = computed(() => Object.keys(props.content).length)

// 其他字段：表单中没有的 Settings 字段，以 JSON 编辑。
const extraText = ref('')

function extraFields() {
  return Object.fromEntries(Object.entries(props.content).filter(([k]) => !knownKeys.has(k)))
}

function resetExtra() {
  const extra = extraFields()
  extraText.value = Object.keys(extra).length ? JSON.stringify(extra, null, 2) : ''
}

watch(() => props.content, resetExtra, { immediate: true })

const extraDirty = computed(() => {
  const extra = extraFields()
  const current = Object.keys(extra).length ? JSON.stringify(extra, null, 2) : ''
  return extraText.value.trim() !== current.trim()
})

function applyExtra() {
  let parsed: unknown = {}
  if (extraText.value.trim()) {
    try {
      parsed = JSON.parse(extraText.value)
    } catch {
      message.error('JSON 格式不正确')
      return
    }
  }

  if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
    message.error('其他字段必须是一个 JSON 对象')
    return
  }

  const known = Object.keys(parsed).filter((k) => knownKeys.has(k))
  if (known.length) {
    message.error(`以下字段请在上方表单中设置：${known.join('、')}`)
    return
  }

  for (const key of Object.keys(extraFields())) {
    delete props.content[key]
  }

  Object.assign(props.content, parsed)
  resetExtra()
  message.success('已应用，保存后生效')
}
</script>

<template>
  <NSpace vertical :size="12">
    <NAlert type="info" :bordered="false">
      默认设置只在客户端<strong>首次启动、尚未完成欢迎向导</strong>时应用，之后客户端上的修改不会被覆盖。
      未设置的项目使用客户端默认值；已设置 {{ configuredCount }} 项。
    </NAlert>

    <NCard v-for="group in settingGroups" :key="group.title" size="small" :title="group.title">
      <div v-for="field in group.fields" :key="field.key" class="st-row">
        <div class="st-label">
          <div>{{ field.label }}</div>
          <NText v-if="field.description" depth="3" class="st-hint">{{ field.description }}</NText>
          <NText depth="3" class="st-hint">客户端默认：{{ defaultLabel(field) }}</NText>
        </div>
        <div class="st-control">
          <NRadioGroup
            v-if="field.type === 'bool'"
            :value="toChoice(content[field.key])"
            size="small"
            :disabled="readonly"
            @update:value="(v: string) => set(field.key, fromChoice(v))"
          >
            <NRadioButton value="default">默认</NRadioButton>
            <NRadioButton value="on">开</NRadioButton>
            <NRadioButton value="off">关</NRadioButton>
          </NRadioGroup>
          <NInputNumber
            v-else-if="field.type === 'int' || field.type === 'number'"
            :value="numberValue(field)"
            size="small"
            clearable
            :min="field.min"
            :max="field.max"
            :step="field.step ?? 1"
            :precision="field.type === 'int' ? 0 : undefined"
            :disabled="readonly"
            placeholder="默认"
            @update:value="(v: number | null) => set(field.key, v)"
          >
            <template v-if="field.unit" #suffix>{{ field.unit }}</template>
          </NInputNumber>
          <NSelect
            v-else-if="field.type === 'select'"
            :value="selectValue(field)"
            :options="field.options"
            size="small"
            clearable
            :disabled="readonly"
            placeholder="默认"
            @update:value="(v: number | null) => set(field.key, v)"
          />
          <NInput
            v-else-if="field.type === 'string'"
            :value="stringValue(field)"
            size="small"
            clearable
            :disabled="readonly"
            placeholder="默认"
            @update:value="(v: string) => set(field.key, v.trim())"
          />
          <NDatePicker
            v-else-if="field.type === 'date'"
            type="date"
            :value="settingToDate(content[field.key])"
            size="small"
            clearable
            :disabled="readonly"
            placeholder="默认"
            @update:value="(v: number | null) => set(field.key, v === null ? null : dateToSetting(v))"
          />
        </div>
      </div>
    </NCard>

    <NCollapse>
      <NCollapseItem title="其他字段（JSON）" name="extra">
        <NText depth="3" style="display: block; margin-bottom: 8px; font-size: 12px">
          表单中没有的设置项可以按客户端 Settings.json 的字段名在这里填写，如 <code>{ "IsSplashEnabled": true }</code>。
        </NText>
        <NInput
          v-model:value="extraText"
          type="textarea"
          :autosize="{ minRows: 4, maxRows: 20 }"
          :readonly="readonly"
          placeholder="{ }"
          style="font-family: ui-monospace, monospace"
        />
        <NSpace style="margin-top: 8px">
          <NButton size="small" type="primary" :disabled="readonly || !extraDirty" @click="applyExtra">应用</NButton>
          <NButton size="small" :disabled="!extraDirty" @click="resetExtra">还原</NButton>
        </NSpace>
      </NCollapseItem>
    </NCollapse>
  </NSpace>
</template>

<style scoped>
.st-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 8px 24px;
  padding: 10px 0;
  border-bottom: 1px solid rgba(128, 128, 128, 0.15);
}

.st-row:last-child {
  border-bottom: none;
}

.st-label {
  flex: 1 1 240px;
  min-width: 0;
}

.st-hint {
  display: block;
  font-size: 12px;
}

.st-control {
  flex: 0 0 260px;
}
</style>
