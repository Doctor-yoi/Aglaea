<script setup lang="ts">
import brandLogo from '@/assets/classisland.svg'
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()

const highlights = [
  { title: '组织架构', description: '按学校、年级、班级管理设备，授权精确到每个节点。' },
  { title: '客户端管理', description: '审批接入、实时在线状态、硬件信息与疑似重装识别。' },
  { title: '插件扩展', description: '服务端与 Web 功能均由插件提供，按需启用。' },
]
</script>

<template>
  <div class="grid min-h-full lg:grid-cols-[minmax(0,5fr)_minmax(0,6fr)]">
    <aside class="auth-showcase relative hidden overflow-hidden px-12 py-10 text-white lg:flex lg:flex-col">
      <div class="flex items-center gap-3 text-lg font-semibold">
        <img :src="brandLogo" alt="" class="size-9 rounded-lg bg-white/90 p-1">
        <span>Aglaea 集控</span>
      </div>
      <div class="mt-auto max-w-md">
        <p class="text-sm font-medium tracking-widest text-white/70">CLASSISLAND 集中管理</p>
        <h1 class="mt-3 text-3xl font-semibold leading-snug">
          统一管理全校的<br>ClassIsland 客户端
        </h1>
        <ul class="mt-8 space-y-5">
          <li v-for="item in highlights" :key="item.title" class="flex gap-3">
            <span class="mt-2 size-1.5 shrink-0 rounded-full bg-white/80" />
            <div>
              <p class="font-medium">{{ item.title }}</p>
              <p class="mt-1 text-sm leading-relaxed text-white/75">{{ item.description }}</p>
            </div>
          </li>
        </ul>
      </div>
      <p class="mt-12 text-xs text-white/60">Aglaea · ClassIsland 集控服务器</p>
    </aside>

    <main class="relative flex min-h-full flex-col px-6 py-8 sm:px-12">
      <div class="flex items-center justify-between">
        <div class="flex items-center gap-2 font-semibold lg:invisible">
          <img :src="brandLogo" alt="" class="size-7">
          <span>Aglaea 集控</span>
        </div>
        <n-button quaternary size="small" @click="themeStore.setMode(themeStore.isDark ? 'light' : 'dark')">
          {{ themeStore.isDark ? '浅色模式' : '深色模式' }}
        </n-button>
      </div>
      <div class="flex flex-1 items-center justify-center py-10">
        <div class="w-full max-w-[400px]">
          <router-view />
        </div>
      </div>
    </main>
  </div>
</template>

<style scoped>
.auth-showcase {
  background:
    radial-gradient(circle at 20% 15%, rgb(255 255 255 / 18%), transparent 45%),
    radial-gradient(circle at 85% 80%, rgb(120 72 8 / 45%), transparent 50%),
    linear-gradient(150deg, #c9922c 0%, #a8701a 55%, #7a4d0c 100%);
}
</style>
