<script setup lang="ts">
defineProps<{
  title: string
}>()
</script>

<template>
  <div class="mb-6 flex min-h-8 flex-wrap items-center justify-between gap-3">
    <h1 class="min-w-0 truncate text-lg font-semibold">
      <slot name="title">{{ title }}</slot>
    </h1>
    <div v-if="$slots.default" class="flex flex-wrap items-center gap-2">
      <slot />
    </div>
  </div>
</template>
