import type { AglaeaWebPlugin, PluginContext, SettingsSection } from 'aglaea-web-sdk'
import type { RouteRecordRaw } from 'vue-router'
import { ExtensionPuzzleOutline } from '@vicons/ionicons5'

import type { PluginWebEntryDto } from '@/api/components'
import { ListPluginWebEntries } from '@/api/services/Plugins'
import { registerClientAction } from '@/clientActions'
import { registerCapabilityLabels } from '@/composables/useCapabilities'
import type { NavItem } from '@/navigation'
import router from '@/router'
import { getErrorMessage } from '@/utils/errors'

export interface PluginSettingsSection extends SettingsSection {
  pluginId: string
}

function joinPath(base: string, path: string) {
  const relative = path.replace(/^\/+/, '')
  return relative ? `${base}/${relative}` : base
}

function isPlugin(value: unknown): value is AglaeaWebPlugin {
  return !!value && typeof value === 'object'
}

/**
 * 插件前端：加载服务器返回的插件入口模块，注册其页面、菜单、客户端操作与设置项。
 */
export const usePluginStore = defineStore('plugins', () => {
  const entries = ref<PluginWebEntryDto[]>([])
  const menus = ref<NavItem[]>([])
  const settings = ref<PluginSettingsSection[]>([])
  /**
   * 加载失败的插件 ID 与原因。
   */
  const errors = ref<Record<string, string>>({})
  const loaded = ref(false)
  let loading: Promise<void> | null = null

  function register(entry: PluginWebEntryDto, plugin: AglaeaWebPlugin) {
    const basePath = `/plugins/${entry.id}`
    const context: PluginContext = { id: entry.id, name: entry.name, version: entry.version, basePath }

    for (const [index, route] of (plugin.routes ?? []).entries()) {
      const record = {
        path: joinPath(basePath, route.path).slice(1),
        name: `plugin:${entry.id}:${index}`,
        component: route.component,
        meta: {
          title: route.title ?? entry.name,
          requiresAuth: true,
          permission: route.permission as string | string[] | undefined,
          global: route.global,
          pluginId: entry.id,
        },
      } as RouteRecordRaw
      router.addRoute('console', record)
    }

    menus.value = [
      ...menus.value,
      ...(plugin.menus ?? []).map((menu, index): NavItem => ({
        key: `plugin:${entry.id}:${index}`,
        label: menu.label,
        icon: menu.icon ?? ExtensionPuzzleOutline,
        to: joinPath(basePath, menu.to),
        permission: menu.permission as string | string[] | undefined,
        global: menu.global,
        group: 'plugins',
        order: menu.order,
      })),
    ]

    for (const action of plugin.clientActions ?? []) {
      registerClientAction({ ...action, source: entry.id })
    }

    if (plugin.capabilityLabels) {
      registerCapabilityLabels(plugin.capabilityLabels)
    }

    settings.value = [...settings.value, ...(plugin.settings ?? []).map((s) => ({ ...s, pluginId: entry.id }))]
    return plugin.setup?.(context)
  }

  async function loadEntry(entry: PluginWebEntryDto) {
    try {
      // 版本号用于在插件更新后绕过浏览器缓存。
      const module = await import(/* @vite-ignore */ `${entry.entryUrl}?v=${encodeURIComponent(entry.version)}`) as { default?: unknown }
      if (!isPlugin(module.default)) {
        throw new Error('入口模块没有默认导出插件定义')
      }

      await register(entry, module.default)
    } catch (error) {
      console.error(`加载插件 ${entry.id} 的前端失败`, error)
      errors.value = { ...errors.value, [entry.id]: getErrorMessage(error, '加载失败') }
    }
  }

  /**
   * 加载全部插件前端（只加载一次）。单个插件失败不影响其它插件和外壳。
   */
  function load(): Promise<void> {
    if (loaded.value) {
      return Promise.resolve()
    }

    loading ??= (async () => {
      try {
        entries.value = await ListPluginWebEntries()
        await Promise.all(entries.value.map(loadEntry))
      } catch (error) {
        console.error('获取插件前端入口失败', error)
      } finally {
        loaded.value = true
        loading = null
      }
    })()
    return loading
  }

  return { entries, menus, settings, errors, loaded, load }
})
