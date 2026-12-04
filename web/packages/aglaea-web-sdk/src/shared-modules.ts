/**
 * Web 外壳通过 import map 提供给插件的模块。插件构建时应把它们声明为外部依赖，
 * 运行时与外壳共用同一个实例（同一个 Vue 应用、路由与 Naive UI 主题）。
 *
 * ```ts
 * // vite.config.ts
 * import { sharedModules } from 'aglaea-web-sdk/shared-modules'
 * export default defineConfig({ build: { rolldownOptions: { external: sharedModules } } })
 * ```
 */
export const sharedModules = ['vue', 'vue-router', 'pinia', 'naive-ui', 'aglaea-web-sdk'] as const

export type SharedModule = (typeof sharedModules)[number]
