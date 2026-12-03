<script setup lang="ts">
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()
</script>

<template>
  <n-layout class="h-full" has-sider>
    <n-layout-sider bordered collapse-mode="width" :collapsed-width="64" :width="220" show-trigger>
      <div class="flex h-16 items-center gap-2 px-5 text-lg font-semibold">
        <img src="@/assets/classisland.svg" alt="" class="size-7">
        <span>Aglaea</span>
      </div>
    </n-layout-sider>
    <n-layout>
      <n-layout-header bordered class="flex h-16 items-center justify-end px-6">
        <n-button quaternary @click="themeStore.setMode(themeStore.isDark ? 'light' : 'dark')">
          {{ themeStore.isDark ? '浅色' : '深色' }}
        </n-button>
      </n-layout-header>
      <n-layout-content content-class="p-6">
        <router-view />
      </n-layout-content>
    </n-layout>
  </n-layout>
</template>
