<script setup lang="ts">
import type { DropdownOption, MenuOption } from 'naive-ui'
import { NIcon } from 'naive-ui'
import type { Component } from 'vue'
import { RouterLink } from 'vue-router'
import {
  DesktopOutline,
  ExitOutline,
  LogOutOutline,
  MoonOutline,
  PersonCircleOutline,
  SunnyOutline,
} from '@vicons/ionicons5'

import brandLogo from '@/assets/classisland.svg'
import RealtimeStatus from '@/components/RealtimeStatus.vue'
import { coreNavItems, usePermissionCheck, type NavItem } from '@/navigation'
import { useAuthStore } from '@/stores/auth'
import { useOrgStore } from '@/stores/org'
import { usePluginStore } from '@/stores/plugins'
import { useRealtimeStore } from '@/stores/realtime'
import { useThemeStore, type ThemeMode } from '@/stores/theme'
import { getErrorMessage } from '@/utils/errors'

const route = useRoute()
const router = useRouter()
const dialog = useDialog()
const message = useMessage()
const auth = useAuthStore()
const org = useOrgStore()
const plugins = usePluginStore()
const realtime = useRealtimeStore()
const themeStore = useThemeStore()
const checkPermission = usePermissionCheck()

const collapsed = ref(false)

function renderIcon(icon?: Component) {
  return icon ? () => h(NIcon, null, { default: () => h(icon) }) : undefined
}

function visible(item: NavItem) {
  if (typeof item.to === 'object' && 'name' in item.to && item.to.name && !router.hasRoute(item.to.name)) {
    return false
  }

  return checkPermission(item)
}

function toOption(item: NavItem): MenuOption {
  return {
    key: item.key,
    icon: renderIcon(item.icon),
    label: () => h(RouterLink, { to: item.to }, { default: () => item.label }),
  }
}

const groupLabels: Record<NonNullable<NavItem['group']>, string> = {
  main: '管理',
  system: '系统',
  plugins: '插件功能',
}

const menuOptions = computed<MenuOption[]>(() => {
  const items = [...coreNavItems, ...plugins.menus].filter(visible)
  const options: MenuOption[] = []
  for (const group of ['main', 'plugins', 'system'] as const) {
    const groupItems = items
      .filter((i) => (i.group ?? 'plugins') === group)
      .sort((a, b) => (a.order ?? 100) - (b.order ?? 100))
    if (groupItems.length === 0) {
      continue
    }

    if (group === 'main') {
      options.push(...groupItems.map(toOption))
    } else {
      options.push({
        type: 'group',
        key: `group-${group}`,
        label: groupLabels[group],
        children: groupItems.map(toOption),
      })
    }
  }

  return options
})

// 当前路由对应的菜单项：按路径前缀匹配最长的一项。
const activeKey = computed(() => {
  const items = [...coreNavItems, ...plugins.menus].filter(visible)
  let best: { key: string, length: number } | null = null
  for (const item of items) {
    const path = router.resolve(item.to).path
    const matches = path === '/' ? route.path === '/' : route.path === path || route.path.startsWith(`${path}/`)
    if (matches && (!best || path.length > best.length)) {
      best = { key: item.key, length: path.length }
    }
  }

  return best?.key ?? null
})

const displayName = computed(() => auth.user?.displayName || auth.user?.userName || '')

const themeOptions: DropdownOption[] = [
  { label: '跟随系统', key: 'system', icon: renderIcon(DesktopOutline) },
  { label: '浅色模式', key: 'light', icon: renderIcon(SunnyOutline) },
  { label: '深色模式', key: 'dark', icon: renderIcon(MoonOutline) },
]

const themeIcon = computed(() => themeStore.mode === 'light'
  ? SunnyOutline
  : themeStore.mode === 'dark' ? MoonOutline : DesktopOutline)

const accountOptions = computed<DropdownOption[]>(() => [
  {
    key: 'header',
    type: 'render',
    render: () => h('div', { class: 'px-4 py-2' }, [
      h('div', { class: 'font-medium' }, displayName.value),
      h('div', { class: 'text-xs text-fg-3' }, `${auth.user?.userName ?? ''}${auth.user?.isRoot ? ' · root' : ''}`),
    ]),
  },
  { key: 'divider', type: 'divider' },
  ...(router.hasRoute('profile')
    ? [{ label: '个人设置', key: 'profile', icon: renderIcon(PersonCircleOutline) }]
    : []),
  { label: '退出登录', key: 'logout', icon: renderIcon(LogOutOutline) },
  { label: '在所有设备上退出', key: 'logout-all', icon: renderIcon(ExitOutline) },
])

async function handleAccountSelect(key: string | number) {
  if (key === 'profile') {
    await router.push({ name: 'profile' })
  } else if (key === 'logout') {
    await auth.logout()
  } else if (key === 'logout-all') {
    dialog.warning({
      title: '在所有设备上退出',
      content: '你在所有浏览器和设备上的登录都会失效，需要重新登录。确定继续吗？',
      positiveText: '退出',
      negativeText: '取消',
      onPositiveClick: async () => {
        try {
          await auth.logout(true)
        } catch (error) {
          message.error(getErrorMessage(error))
          return false
        }
      },
    })
  }
}

onMounted(() => {
  void org.load().catch((error) => message.error(`加载组织架构失败：${getErrorMessage(error)}`))
  void realtime.connect()
})
</script>

<template>
  <n-layout class="h-full" has-sider>
    <n-layout-sider
      bordered
      collapse-mode="width"
      :collapsed-width="64"
      :width="224"
      :collapsed="collapsed"
      show-trigger="bar"
      :native-scrollbar="false"
      @collapse="collapsed = true"
      @expand="collapsed = false"
    >
      <router-link to="/" class="flex h-14 items-center gap-2.5 overflow-hidden px-5 text-base font-semibold text-inherit no-underline">
        <img :src="brandLogo" alt="" class="size-7 shrink-0">
        <span v-show="!collapsed" class="whitespace-nowrap">Aglaea 集控</span>
      </router-link>
      <n-menu
        :value="activeKey"
        :options="menuOptions"
        :collapsed="collapsed"
        :collapsed-width="64"
        :collapsed-icon-size="20"
        :indent="20"
      />
    </n-layout-sider>
    <n-layout :native-scrollbar="false" content-class="min-h-full flex flex-col">
      <n-layout-header bordered class="sticky top-0 z-10 flex h-14 shrink-0 items-center gap-3 px-6">
        <div class="min-w-0 flex-1 truncate text-base font-medium">{{ route.meta.title }}</div>
        <RealtimeStatus />
        <n-dropdown trigger="click" :options="themeOptions" :value="themeStore.mode" @select="(key: string) => themeStore.setMode(key as ThemeMode)">
          <n-button quaternary circle aria-label="切换主题">
            <template #icon>
              <n-icon :component="themeIcon" />
            </template>
          </n-button>
        </n-dropdown>
        <n-dropdown trigger="click" :options="accountOptions" placement="bottom-end" @select="handleAccountSelect">
          <button type="button" class="flex cursor-pointer items-center gap-2 rounded-full border-0 bg-transparent py-1 pl-1 pr-3 text-inherit hover:bg-hover">
            <n-avatar round :size="28" class="bg-brand-primary! text-sm text-white!">
              {{ displayName.slice(0, 1).toUpperCase() }}
            </n-avatar>
            <span class="hidden max-w-40 truncate text-sm sm:inline">{{ displayName }}</span>
          </button>
        </n-dropdown>
      </n-layout-header>
      <main class="flex-1 p-6">
        <router-view v-slot="{ Component, route: viewRoute }">
          <component :is="Component" :key="viewRoute.matched.at(-1)?.path" />
        </router-view>
      </main>
    </n-layout>
  </n-layout>
</template>
