<script setup lang="ts">
import { copyText } from '@/utils/format'

const props = defineProps<{ codes: string[] }>()
const show = defineModel<boolean>('show', { required: true })
const emit = defineEmits<{ closed: [] }>()
const message = useMessage()

async function copy() {
  try {
    await copyText(props.codes.join('\n'))
    message.success('已复制')
  } catch {
    message.error('复制失败')
  }
}

function download() {
  const url = URL.createObjectURL(new Blob([`${props.codes.join('\n')}\n`], { type: 'text/plain;charset=utf-8' }))
  const a = document.createElement('a')
  a.href = url
  a.download = 'aglaea-recovery-codes.txt'
  a.click()
  URL.revokeObjectURL(url)
}

function close() {
  show.value = false
  emit('closed')
}
</script>

<template>
  <n-modal
    v-model:show="show"
    preset="card"
    title="恢复代码（仅显示一次）"
    class="max-w-md"
    :mask-closable="false"
    :closable="false"
    :close-on-esc="false"
  >
    <div class="grid grid-cols-2 gap-x-6 gap-y-2 font-mono text-sm">
      <span v-for="code in codes" :key="code" class="tracking-wider">{{ code }}</span>
    </div>
    <template #footer>
      <div class="flex gap-2">
        <n-button @click="copy">复制</n-button>
        <n-button @click="download">下载</n-button>
        <n-button class="ml-auto" type="primary" @click="close">完成</n-button>
      </div>
    </template>
  </n-modal>
</template>
