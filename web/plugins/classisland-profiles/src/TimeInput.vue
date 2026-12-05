<script setup lang="ts">
import { ref, watch } from 'vue'
import { NInput } from 'naive-ui'

import { parseTime, shortTime } from './profile'

/**
 * 时刻输入框：可以输入 8:00、0800、08:00:30 等，失去焦点或回车时规范化。
 */
const props = defineProps<{ readonly?: boolean }>()
const value = defineModel<string>({ required: true })

const text = ref(shortTime(value.value))
const invalid = ref(false)

watch(value, (v) => {
  text.value = shortTime(v)
  invalid.value = false
})

function commit() {
  if (props.readonly) {
    return
  }

  const parsed = parseTime(text.value)
  invalid.value = parsed === null
  if (parsed) {
    value.value = parsed
    text.value = shortTime(parsed)
  }
}
</script>

<template>
  <NInput v-model:value="text" size="small" :readonly="readonly" :status="invalid ? 'error' : undefined"
          placeholder="08:00" style="width: 86px" @blur="commit" @keyup.enter="commit" />
</template>
