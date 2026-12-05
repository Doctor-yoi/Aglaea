<script setup lang="ts">
import { NAlert, NCard, NRadioButton, NRadioGroup, NTable, NText } from 'naive-ui'
import { ConfigObjectWorkspace, type ConfigContent } from 'aglaea-classisland-web'

import { policyFields } from './policy'

function createContent(): ConfigContent {
  return Object.fromEntries(policyFields.map((f) => [f.key, null]))
}

function normalize(content: ConfigContent): ConfigContent {
  return { ...createContent(), ...content }
}

// 单选按钮的值不能为 null，用字符串表示三种状态。
function toChoice(value: unknown) {
  return value === true ? 'on' : value === false ? 'off' : 'inherit'
}

function fromChoice(choice: string) {
  return choice === 'on' ? true : choice === 'off' ? false : null
}

function defaultLabel(value: boolean) {
  return value ? '开' : '关'
}
</script>

<template>
  <ConfigObjectWorkspace
    kind="Policy"
    title="策略"
    description="限制客户端上可以进行的操作。同一客户端获得多个策略时，按字段合并，离客户端更近的分配优先。"
    :create-content="createContent"
    :normalize="normalize"
  >
    <template #editor="{ content, readonly }">
      <NCard size="small" title="限制策略">
        <NAlert type="info" :bordered="false" style="margin-bottom: 12px">
          “继承”表示使用上级节点分配的策略；都没有设置时使用客户端默认值。
        </NAlert>
        <NTable size="small" :bordered="false" :single-line="false">
          <thead>
            <tr>
              <th>项目</th>
              <th style="width: 220px">设置</th>
              <th style="width: 100px">客户端默认</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="field in policyFields" :key="field.key">
              <td>{{ field.label }}</td>
              <td>
                <NRadioGroup
                  :value="toChoice(content[field.key])"
                  size="small"
                  :disabled="readonly"
                  @update:value="(v: string) => (content[field.key] = fromChoice(v))"
                >
                  <NRadioButton value="inherit">继承</NRadioButton>
                  <NRadioButton value="on">开</NRadioButton>
                  <NRadioButton value="off">关</NRadioButton>
                </NRadioGroup>
              </td>
              <td><NText depth="3">{{ defaultLabel(field.defaultValue) }}</NText></td>
            </tr>
          </tbody>
        </NTable>
      </NCard>
    </template>
  </ConfigObjectWorkspace>
</template>
