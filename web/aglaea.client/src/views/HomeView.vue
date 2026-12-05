<script setup lang="ts">
import ClientSummary from '@/components/ClientSummary.vue'
import PageHeader from '@/components/PageHeader.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { useOrgStore } from '@/stores/org'

const org = useOrgStore()
const { can } = useAccess()

// 每个授权范围的最上层节点各显示一份统计。
const nodes = computed(() => org.nodes.filter((n) => n.accessible
  && can(Permissions.ClientsRead, n.id)
  && !(n.parentId && can(Permissions.ClientsRead, n.parentId))))
</script>

<template>
  <div class="mx-auto max-w-4xl">
    <PageHeader title="概览" />
    <n-empty v-if="org.loaded && nodes.length === 0" class="py-24" description="尚未获得任何授权，请联系管理员" />
    <section v-for="node in nodes" :key="node.id" class="mb-12">
      <RouterLink
        :to="{ name: 'clients', query: node.parentId ? { node: node.id } : {} }"
        class="mb-4 inline-block text-sm font-medium text-fg-2 no-underline hover:text-fg"
      >
        {{ org.displayPath(node.id) }}
      </RouterLink>
      <ClientSummary :node-id="node.id" />
    </section>
  </div>
</template>
