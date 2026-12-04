<script setup lang="ts">
const route = useRoute()
const from = computed(() => typeof route.query.from === 'string' ? route.query.from : null)
</script>

<template>
  <div class="flex min-h-[60vh] items-center justify-center">
    <n-result status="403" title="没有权限" description="你的账户没有访问此页面所需的权限。如需访问，请联系管理员为你授予相应的角色。">
      <template #footer>
        <div class="flex flex-col items-center gap-2">
          <n-text v-if="from" depth="3" class="text-xs">{{ from }}</n-text>
          <n-button @click="$router.push('/')">返回概览</n-button>
        </div>
      </template>
    </n-result>
  </div>
</template>
