<script setup lang="ts">
import { JsonSchemaForm, type JsonSchemaFormInstance } from 'aglaea-web-sdk'

import type { PluginSettingsSection } from '@/stores/plugins'
import { getErrorMessage } from '@/utils/errors'

/**
 * 按插件提供的 JSON Schema 渲染设置表单，通过插件的 load、save 读写。
 */
const props = defineProps<{ section: PluginSettingsSection }>()

const message = useMessage()
const formRef = ref<JsonSchemaFormInstance | null>(null)
const value = ref<Record<string, unknown> | null>(null)
const saved = ref('')
const error = ref<string | null>(null)
const saving = ref(false)

const dirty = computed(() => value.value !== null && JSON.stringify(value.value) !== saved.value)

async function load() {
  try {
    value.value = await props.section.load?.() ?? {}
    saved.value = JSON.stringify(value.value)
    error.value = null
  } catch (e) {
    error.value = getErrorMessage(e, '加载设置失败')
  }
}

onMounted(load)

async function save() {
  try {
    await formRef.value?.validate()
  } catch {
    return
  }

  saving.value = true
  try {
    await props.section.save?.(value.value ?? {})
    saved.value = JSON.stringify(value.value)
    message.success('已保存')
  } catch (e) {
    message.error(getErrorMessage(e))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <n-alert v-if="error" type="error" :show-icon="false">{{ error }}</n-alert>
  <n-skeleton v-else-if="value === null" text :repeat="3" />
  <div v-else>
    <JsonSchemaForm ref="formRef" v-model:value="value" :schema="section.schema!" :disabled="!section.save" />
    <div v-if="section.save" class="flex gap-2">
      <n-button type="primary" :disabled="!dirty" :loading="saving" @click="save">保存</n-button>
      <n-button v-if="dirty" quaternary @click="value = JSON.parse(saved)">撤销</n-button>
    </div>
  </div>
</template>
