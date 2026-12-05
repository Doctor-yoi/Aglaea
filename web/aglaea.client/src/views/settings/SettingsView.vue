<script setup lang="ts">
import type { SystemInfo } from '@/api/components'
import { GetSystemInfo } from '@/api/services/System'
import PageHeader from '@/components/PageHeader.vue'
import { usePermissionCheck } from '@/navigation'
import { usePluginStore } from '@/stores/plugins'
import PluginSettingsForm from './PluginSettingsForm.vue'

const plugins = usePluginStore()
const appVersion = __APP_VERSION__
const allowed = usePermissionCheck()

const info = ref<SystemInfo | null>(null)
onMounted(async () => {
  try {
    info.value = await GetSystemInfo()
  } catch {
    info.value = null
  }
})

const sections = computed(() => plugins.settings
  .filter((s) => allowed({ permission: s.permission as string | string[] | undefined, global: s.global })))

const pluginNames = computed(() => new Map(plugins.entries.map((e) => [e.id, e.name])))
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <PageHeader title="设置" />

    <section v-for="section in sections" :key="`${section.pluginId}:${section.id}`" class="mb-12">
      <h2 class="mb-4 flex items-baseline gap-2 text-base font-medium">
        {{ section.title }}
        <span class="text-xs font-normal text-fg-3">{{ pluginNames.get(section.pluginId) ?? section.pluginId }}</span>
      </h2>
      <component :is="section.component" v-if="section.component" />
      <PluginSettingsForm v-else-if="section.schema" :section="section" />
    </section>

    <section>
      <h2 class="mb-4 text-base font-medium">关于</h2>
      <dl class="m-0 grid grid-cols-[8rem_1fr] gap-x-6 gap-y-2.5 text-sm">
        <dt class="text-fg-3">服务器</dt>
        <dd class="m-0">{{ info ? `${info.name} ${info.version}` : '—' }}</dd>
        <dt class="text-fg-3">管理平台</dt>
        <dd class="m-0">{{ appVersion }}</dd>
        <template v-for="entry in plugins.entries" :key="entry.id">
          <dt class="truncate text-fg-3">{{ entry.name }}</dt>
          <dd class="m-0">
            {{ entry.version }}
            <span v-if="plugins.errors[entry.id]" class="ml-2 text-danger">前端加载失败：{{ plugins.errors[entry.id] }}</span>
          </dd>
        </template>
      </dl>
    </section>
  </div>
</template>
