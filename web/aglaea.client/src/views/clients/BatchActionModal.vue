<script setup lang="ts">
import { JsonSchemaForm, type JsonSchemaFormInstance } from 'aglaea-web-sdk'

import type { ClientDto } from '@/api/components'
import { GetClientCapabilities } from '@/api/services/Clients'
import type { ClientAction } from '@/clientActions'
import { partitionByCapability } from '@/composables/useCapabilities'
import { mapSettled } from '@/utils/concurrency'
import { getErrorMessage } from '@/utils/errors'

const props = defineProps<{
  action: ClientAction | null
  clients: ClientDto[]
}>()

const show = defineModel<boolean>('show', { required: true })
const emit = defineEmits<{ done: [] }>()

type Row = { client: ClientDto, reason: string }

const phase = ref<'checking' | 'ready' | 'running' | 'done'>('checking')
const supported = ref<ClientDto[]>([])
const skipped = ref<Row[]>([])
const failed = ref<Row[]>([])
const formRef = ref<JsonSchemaFormInstance | null>(null)
const input = ref<Record<string, unknown>>({})

const nameOf = (c: ClientDto) => c.displayName || c.computerName || c.cuid

watch(show, async (value) => {
  if (!value || !props.action) {
    return
  }

  phase.value = 'checking'
  failed.value = []
  input.value = props.action.form?.initial?.() ?? {}
  // 列表接口不返回能力，逐个查询选中的客户端。
  const results = await mapSettled(props.clients, (c) => GetClientCapabilities({ pathParams: { id: c.id } }))
  const capabilities = new Map(results.filter((r) => r.ok).map((r) => [r.item.id, r.value.capabilities]))
  const partition = partitionByCapability(props.clients, (c) => capabilities.get(c.id), props.action.requires)
  supported.value = partition.supported
  skipped.value = partition.skipped.map(({ item, missing }) => ({
      client: item,
      reason: capabilities.has(item.id) ? `不支持 ${missing.join('、')}` : '无法获取能力',
    }))
  phase.value = 'ready'
})

async function run() {
  if (!props.action) {
    return
  }

  if (props.action.form) {
    try {
      await formRef.value?.validate()
    } catch {
      return
    }
  }

  phase.value = 'running'
  try {
    const result = await props.action.run(supported.value.map((c) => c.id),
      props.action.form ? structuredClone(toRaw(input.value)) : undefined)
    const byId = new Map(props.clients.map((c) => [c.id, c]))
    failed.value = (result?.failed ?? []).flatMap((f) => {
      const client = byId.get(f.clientId)
      return client ? [{ client, reason: f.message }] : []
    })
  } catch (error) {
    failed.value = supported.value.map((client) => ({ client, reason: getErrorMessage(error) }))
  }

  phase.value = 'done'
  emit('done')
}

const succeededCount = computed(() => supported.value.length - failed.value.length)
</script>

<template>
  <n-modal v-model:show="show" preset="card" :title="action?.label" class="max-w-lg" :mask-closable="phase !== 'running'">
    <n-spin :show="phase === 'checking'">
      <div class="min-h-16">
        <p v-if="phase === 'ready' || phase === 'running'" class="text-sm">
          <span class="text-lg font-semibold">{{ supported.length }}</span>
          <span class="text-fg-3"> / {{ clients.length }} 台支持</span>
        </p>
        <div v-if="action?.form && (phase === 'ready' || phase === 'running')" class="mt-4">
          <JsonSchemaForm ref="formRef" v-model:value="input" :schema="action.form.schema" :disabled="phase === 'running'" />
        </div>
        <p v-else-if="phase === 'done'" class="text-sm">
          已执行 <span class="font-semibold">{{ succeededCount }}</span> 台<template v-if="failed.length">，失败 {{ failed.length }} 台</template><template v-if="skipped.length">，跳过 {{ skipped.length }} 台</template>
        </p>

        <template v-for="group in [{ title: '失败', rows: failed }, { title: '跳过', rows: skipped }]" :key="group.title">
          <div v-if="group.rows.length && phase !== 'checking'" class="mt-4">
            <div class="mb-1 text-xs text-fg-3">{{ group.title }}</div>
            <n-scrollbar class="max-h-48">
              <div v-for="row in group.rows" :key="row.client.id" class="flex justify-between gap-4 py-1 text-sm">
                <span class="truncate">{{ nameOf(row.client) }}</span>
                <span class="shrink-0 text-fg-3">{{ row.reason }}</span>
              </div>
            </n-scrollbar>
          </div>
        </template>
      </div>
    </n-spin>
    <template #footer>
      <div class="flex justify-end gap-2">
        <template v-if="phase === 'done'">
          <n-button type="primary" @click="show = false">完成</n-button>
        </template>
        <template v-else>
          <n-button :disabled="phase === 'running'" @click="show = false">取消</n-button>
          <n-button type="primary" :disabled="phase !== 'ready' || supported.length === 0" :loading="phase === 'running'" @click="run">
            对 {{ supported.length }} 台执行
          </n-button>
        </template>
      </div>
    </template>
  </n-modal>
</template>
