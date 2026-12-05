<script setup lang="ts">
import { NCheckbox, NForm, NFormItem, NGrid, NFormItemGi, NInput, NInputNumber, NSpace } from 'naive-ui'

import type { NotificationContent } from './api'

defineProps<{ disabled?: boolean }>()
const content = defineModel<NotificationContent>({ required: true })
</script>

<template>
  <NForm :model="content" :disabled="disabled" label-placement="top">
    <NFormItem label="标题" path="mask">
      <NInput v-model:value="content.mask" maxlength="64" placeholder="留空时显示“集控通知”" />
    </NFormItem>
    <NFormItem label="正文" path="content" required>
      <NInput v-model:value="content.content" type="textarea" maxlength="2000" show-count
              :autosize="{ minRows: 3, maxRows: 8 }" placeholder="通知内容，在客户端上滚动显示" />
    </NFormItem>
    <NGrid :cols="2" :x-gap="12">
      <NFormItemGi label="单次显示时长（秒）">
        <NInputNumber v-model:value="content.durationSeconds" :min="1" :max="600" style="width: 100%" />
      </NFormItemGi>
      <NFormItemGi label="重复次数">
        <NInputNumber v-model:value="content.repeatCount" :min="1" :max="20" :precision="0" style="width: 100%" />
      </NFormItemGi>
    </NGrid>
    <NFormItem label="提醒方式" :show-feedback="false">
      <NSpace>
        <NCheckbox v-model:checked="content.isEmergency">紧急（插队显示）</NCheckbox>
        <NCheckbox v-model:checked="content.isSoundEnabled">提示音</NCheckbox>
        <NCheckbox v-model:checked="content.isEffectEnabled">提醒特效</NCheckbox>
        <NCheckbox v-model:checked="content.isSpeechEnabled">朗读</NCheckbox>
        <NCheckbox v-model:checked="content.isTopmost">置顶</NCheckbox>
      </NSpace>
    </NFormItem>
  </NForm>
</template>
