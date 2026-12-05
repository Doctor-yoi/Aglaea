<script setup lang="ts">
import { NButton, NTag, NText, type DataTableColumns } from 'naive-ui'

import type { EnrollmentCodeDto } from '@/api/components'
import { CreateEnrollmentCode, ListEnrollmentCodes, RevokeEnrollmentCode } from '@/api/services/Organization'
import { getErrorMessage } from '@/utils/errors'
import { copyText, formatDateTime } from '@/utils/format'

const props = defineProps<{ nodeId: string }>()

const message = useMessage()
const dialog = useDialog()

const codes = ref<EnrollmentCodeDto[]>([])
const loading = ref(false)
const showInactive = ref(false)

const visibleCodes = computed(() => showInactive.value ? codes.value : codes.value.filter((c) => c.isUsable))
const inactiveCount = computed(() => codes.value.filter((c) => !c.isUsable).length)

async function load() {
  loading.value = true
  try {
    codes.value = await ListEnrollmentCodes({ pathParams: { id: props.nodeId } })
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

function statusOf(code: EnrollmentCodeDto): { label: string, type: 'success' | 'default' | 'warning' } {
  if (code.isRevoked) {
    return { label: '已作废', type: 'default' }
  }

  if (code.isUsable) {
    return { label: '可用', type: 'success' }
  }

  if (code.expiresAt && new Date(code.expiresAt) <= new Date()) {
    return { label: '已过期', type: 'default' }
  }

  return { label: '已用完', type: 'default' }
}

async function copy(code: string) {
  try {
    await copyText(code)
    message.success(`已复制 ${code}`)
  } catch {
    message.error('复制失败')
  }
}

function revoke(code: EnrollmentCodeDto) {
  dialog.warning({
    title: `作废注册码 ${code.code}`,
    content: '已加入的客户端不受影响。',
    positiveText: '作废',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await RevokeEnrollmentCode({ pathParams: { id: code.id } })
        await load()
      } catch (error) {
        message.error(getErrorMessage(error))
        return false
      }
    },
  })
}

const columns: DataTableColumns<EnrollmentCodeDto> = [
  {
    title: '注册码',
    key: 'code',
    width: 130,
    render: (row) => h(NButton, {
      text: true,
      class: 'font-mono tracking-wider',
      title: '复制',
      onClick: () => copy(row.code),
    }, { default: () => row.code }),
  },
  {
    title: '状态',
    key: 'status',
    width: 90,
    render: (row) => {
      const status = statusOf(row)
      return h(NTag, { size: 'small', bordered: false, type: status.type }, { default: () => status.label })
    },
  },
  {
    title: '已使用',
    key: 'usedCount',
    width: 90,
    render: (row) => row.maxUses == null ? `${row.usedCount}` : `${row.usedCount} / ${row.maxUses}`,
  },
  {
    title: '审批',
    key: 'requiresApproval',
    width: 80,
    render: (row) => row.requiresApproval ? '需要' : h(NText, { depth: 3 }, { default: () => '—' }),
  },
  { title: '过期时间', key: 'expiresAt', width: 170, render: (row) => formatDateTime(row.expiresAt) },
  { title: '备注', key: 'note', minWidth: 120, ellipsis: { tooltip: true }, render: (row) => row.note ?? '' },
  {
    title: '',
    key: 'actions',
    width: 70,
    align: 'right',
    render: (row) => row.isRevoked
      ? null
      : h(NButton, { size: 'small', quaternary: true, type: 'error', onClick: () => revoke(row) }, { default: () => '作废' }),
  },
]

// 创建
const showCreate = ref(false)
const creating = ref(false)
const form = reactive({
  requiresApproval: false,
  expiresAt: null as number | null,
  maxUses: null as number | null,
  note: '',
})

function openCreate() {
  form.requiresApproval = false
  form.expiresAt = null
  form.maxUses = null
  form.note = ''
  showCreate.value = true
}

async function create() {
  creating.value = true
  try {
    const code = await CreateEnrollmentCode({
      pathParams: { id: props.nodeId },
      data: {
        requiresApproval: form.requiresApproval,
        expiresAt: form.expiresAt ? new Date(form.expiresAt).toISOString() : null,
        maxUses: form.maxUses,
        note: form.note.trim() || null,
      },
    })
    showCreate.value = false
    await load()
    await copy(code.code)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    creating.value = false
  }
}

watch(() => props.nodeId, load, { immediate: true })
</script>

<template>
  <div>
    <div class="mb-3 flex items-center gap-3">
      <n-button size="small" type="primary" @click="openCreate">新建注册码</n-button>
      <n-checkbox v-if="inactiveCount > 0" v-model:checked="showInactive" size="small">
        显示已失效（{{ inactiveCount }}）
      </n-checkbox>
    </div>
    <n-data-table
      :columns="columns"
      :data="visibleCodes"
      :loading="loading"
      :row-key="(row: EnrollmentCodeDto) => row.id"
      :row-class-name="(row: EnrollmentCodeDto) => row.isUsable ? '' : 'opacity-50'"
      size="small"
      :bordered="false"
      :scroll-x="740"
    />

    <n-modal v-model:show="showCreate" preset="card" title="新建注册码" class="max-w-md">
      <n-form label-placement="left" label-width="6rem" @submit.prevent="create">
        <n-form-item label="需要审批">
          <n-switch v-model:value="form.requiresApproval" />
        </n-form-item>
        <n-form-item label="过期时间">
          <n-date-picker
            v-model:value="form.expiresAt"
            type="datetime"
            clearable
            placeholder="永不过期"
            class="w-full"
            :is-date-disabled="(ts: number) => ts < Date.now() - 86_400_000"
          />
        </n-form-item>
        <n-form-item label="最多使用">
          <n-input-number v-model:value="form.maxUses" :min="1" :precision="0" clearable placeholder="不限" class="w-full">
            <template #suffix>次</template>
          </n-input-number>
        </n-form-item>
        <n-form-item label="备注">
          <n-input v-model:value="form.note" maxlength="200" />
        </n-form-item>
      </n-form>
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showCreate = false">取消</n-button>
          <n-button type="primary" :loading="creating" @click="create">创建并复制</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>
