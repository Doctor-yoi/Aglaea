<script setup lang="ts">
import PageHeader from '@/components/PageHeader.vue'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const hasAccess = computed(() => auth.access?.isRoot || (auth.access?.grants.length ?? 0) > 0)
</script>

<template>
  <div class="mx-auto max-w-6xl">
    <PageHeader title="概览" />
    <n-empty v-if="!hasAccess" class="py-24" description="尚未获得任何授权，请联系管理员" />
  </div>
</template>
