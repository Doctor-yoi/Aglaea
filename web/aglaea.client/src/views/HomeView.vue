<script setup lang="ts">
import { coreNavItems, usePermissionCheck } from '@/navigation'
import { useAuthStore } from '@/stores/auth'

const router = useRouter()
const auth = useAuthStore()
const checkPermission = usePermissionCheck()

const shortcuts = computed(() => coreNavItems.filter((item) => item.key !== 'home'
  && typeof item.to === 'object' && 'name' in item.to && item.to.name && router.hasRoute(item.to.name)
  && checkPermission(item)))

const greeting = computed(() => {
  const hour = new Date().getHours()
  return hour < 6 ? '夜深了' : hour < 12 ? '上午好' : hour < 18 ? '下午好' : '晚上好'
})
</script>

<template>
  <div class="mx-auto flex max-w-6xl flex-col gap-6">
    <div>
      <h1 class="text-xl font-semibold">{{ greeting }}，{{ auth.user?.displayName }}</h1>
      <p class="mt-1 text-sm text-fg-3">
        <template v-if="auth.user?.lastLoginAt">
          上次登录：<n-time :time="new Date(auth.user.lastLoginAt)" />
        </template>
      </p>
    </div>

    <n-alert v-if="auth.access && !auth.access.isRoot && auth.access.grants.length === 0" type="info" title="尚未获得授权">
      你的账户还没有任何节点上的角色，暂时只能修改个人设置。请联系管理员在组织架构中为你授权。
    </n-alert>

    <div v-if="shortcuts.length" class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      <router-link v-for="item in shortcuts" :key="item.key" :to="item.to" class="no-underline">
        <n-card hoverable size="small" class="h-full">
          <div class="flex items-center gap-3">
            <div class="flex size-10 items-center justify-center rounded-lg bg-brand-primary-soft text-brand-primary">
              <n-icon :component="item.icon" :size="22" />
            </div>
            <div class="font-medium">{{ item.label }}</div>
          </div>
        </n-card>
      </router-link>
    </div>
  </div>
</template>
