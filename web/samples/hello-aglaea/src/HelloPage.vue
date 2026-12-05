<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { NButton, NCard, NDescriptions, NDescriptionsItem, NInput, NSpace, NTime, useMessage } from 'naive-ui'
import { getErrorMessage, request, useCurrentUser } from 'aglaea-web-sdk'

interface Hello {
  message: string
  serverTime: string
  onlineClients: number
  pluginVersion: string
}

const message = useMessage()
const user = useCurrentUser()
const name = ref(user.value?.displayName ?? '')
const hello = ref<Hello | null>(null)
const loading = ref(false)

async function load() {
  loading.value = true
  try {
    hello.value = await request<Hello>('/api/v1/samples/hello', { query: { name: name.value || undefined } })
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)
</script>

<template>
  <NCard title="Aglaea 示例插件" size="small">
    <NSpace vertical :size="16">
      <NSpace>
        <NInput v-model:value="name" placeholder="你的名字" style="width: 200px" @keyup.enter="load" />
        <NButton type="primary" :loading="loading" @click="load">打招呼</NButton>
      </NSpace>
      <NDescriptions v-if="hello" bordered :column="1" label-placement="left" size="small">
        <NDescriptionsItem label="服务器说">{{ hello.message }}</NDescriptionsItem>
        <NDescriptionsItem label="服务器时间"><NTime :time="new Date(hello.serverTime)" /></NDescriptionsItem>
        <NDescriptionsItem label="在线客户端">{{ hello.onlineClients }} 台（你有权限的节点）</NDescriptionsItem>
        <NDescriptionsItem label="插件版本">{{ hello.pluginVersion }}</NDescriptionsItem>
      </NDescriptions>
    </NSpace>
  </NCard>
</template>
