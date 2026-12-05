<script setup lang="ts">
import type { FormInst, FormRules, SelectOption } from 'naive-ui'

import type { OrgNodeDto } from '@/api/components'
import { CreateOrgNode, UpdateOrgNode } from '@/api/services/Organization'
import { orgKindLabels } from '@/stores/org'
import { getErrorMessage } from '@/utils/errors'

const props = defineProps<{
  /**
   * 编辑的节点；为空时在 parent 下创建子节点。
   */
  node?: OrgNodeDto | null
  parent?: OrgNodeDto | null
}>()

const show = defineModel<boolean>('show', { required: true })
const emit = defineEmits<{ saved: [node: OrgNodeDto] }>()
const message = useMessage()

const formRef = ref<FormInst | null>(null)
const saving = ref(false)
const form = reactive({ name: '', kind: 'class', sortOrder: 0 })
const isRoot = computed(() => props.node?.parentId === null)

const childKind: Record<string, string> = { root: 'school', school: 'grade', grade: 'class', class: 'group' }

const kindOptions = computed<SelectOption[]>(() => {
  const options = Object.entries(orgKindLabels)
    .filter(([value]) => value !== 'root')
    .map(([value, label]) => ({ value, label }))
  if (form.kind && !orgKindLabels[form.kind]) {
    options.push({ value: form.kind, label: form.kind })
  }

  return isRoot.value ? [{ value: 'root', label: orgKindLabels.root! }] : options
})

const rules: FormRules = {
  name: { required: true, message: '请输入名称', trigger: 'blur' },
  kind: {
    required: true,
    trigger: ['blur', 'change'],
    validator: (_rule, value: string) => {
      if (!value) {
        return new Error('请选择类型')
      }

      return isRoot.value || /^[a-z0-9-]+$/.test(value) || new Error('自定义类型只能包含小写字母、数字和连字符')
    },
  },
}

watch(show, (value) => {
  if (!value) {
    return
  }

  form.name = props.node?.name ?? ''
  form.kind = props.node?.kind ?? childKind[props.parent?.kind ?? ''] ?? 'group'
  form.sortOrder = Number(props.node?.sortOrder ?? 0)
})

async function submit() {
  try {
    await formRef.value?.validate()
  } catch {
    return
  }

  saving.value = true
  try {
    const saved = props.node
      ? await UpdateOrgNode({
          pathParams: { id: props.node.id },
          data: { name: form.name.trim(), kind: form.kind, sortOrder: form.sortOrder },
        })
      : await CreateOrgNode({
          data: { parentId: props.parent!.id, name: form.name.trim(), kind: form.kind, sortOrder: form.sortOrder },
        })
    show.value = false
    emit('saved', saved)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <n-modal
    v-model:show="show"
    preset="card"
    :title="node ? '编辑节点' : `在「${parent?.name}」下添加`"
    class="max-w-md"
  >
    <n-form ref="formRef" :model="form" :rules="rules" label-placement="left" label-width="4rem" :show-require-mark="false" @submit.prevent="submit">
      <n-form-item label="名称" path="name">
        <n-input v-model:value="form.name" :input-props="{ autofocus: true }" />
      </n-form-item>
      <n-form-item label="类型" path="kind">
        <n-select v-model:value="form.kind" :options="kindOptions" :disabled="isRoot" filterable tag />
      </n-form-item>
      <n-form-item label="排序" path="sortOrder">
        <n-input-number v-model:value="form.sortOrder" :precision="0" class="w-full" />
      </n-form-item>
    </n-form>
    <template #footer>
      <div class="flex justify-end gap-2">
        <n-button @click="show = false">取消</n-button>
        <n-button type="primary" :loading="saving" @click="submit">保存</n-button>
      </div>
    </template>
  </n-modal>
</template>
