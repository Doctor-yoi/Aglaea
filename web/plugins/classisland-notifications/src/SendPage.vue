<script setup lang="ts">
import { computed, ref } from 'vue'
import { NAlert, NButton, NCard, NSpace, useMessage } from 'naive-ui'
import { getErrorMessage } from 'aglaea-web-sdk'

import { defaultContent, notificationApi, type NotificationRecord } from './api'
import DeliveryResult from './DeliveryResult.vue'
import NotificationContentForm from './NotificationContentForm.vue'
import TargetPicker from './TargetPicker.vue'

const message = useMessage()

const content = ref(defaultContent())
const orgNodeIds = ref<string[]>([])
const clientIds = ref<string[]>([])
const sending = ref(false)
const result = ref<NotificationRecord | null>(null)

const canSend = computed(() => content.value.content.trim() !== ''
  && orgNodeIds.value.length + clientIds.value.length > 0)

async function send() {
  sending.value = true
  try {
    result.value = await notificationApi.send(content.value, {
      orgNodeIds: orgNodeIds.value,
      clientIds: clientIds.value,
    })
    message.success('已发送')
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    sending.value = false
  }
}
</script>

<template>
  <NSpace vertical :size="16" style="max-width: 860px">
    <NCard title="发送对象" size="small">
      <TargetPicker v-model:org-node-ids="orgNodeIds" v-model:client-ids="clientIds" :disabled="sending" />
    </NCard>
    <NCard title="通知内容" size="small">
      <NotificationContentForm v-model="content" :disabled="sending" />
      <NSpace justify="end">
        <NButton type="primary" :disabled="!canSend" :loading="sending" @click="send">立即发送</NButton>
      </NSpace>
    </NCard>
    <NCard v-if="result" title="发送结果" size="small" closable @close="result = null">
      <NAlert type="info" :bordered="false" style="margin-bottom: 12px">
        通知只发送给当前在线的客户端，不在线的客户端上线后不会补发。
      </NAlert>
      <DeliveryResult :deliveries="result.deliveries" />
    </NCard>
  </NSpace>
</template>
