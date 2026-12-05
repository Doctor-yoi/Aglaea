/**
 * Aglaea 插件前端 SDK。
 *
 * 插件前端是一个 ES 模块，默认导出 {@link definePlugin} 的结果。`vue`、`vue-router`、`pinia`、`naive-ui`
 * 与本包由 Web 外壳通过 import map 提供，构建插件时应声明为外部依赖（见 `aglaea-web-sdk/shared-modules`）。
 */
export * from './capabilities'
export * from './host'
export * from './plugin'
export * from './schema'
export * from './JsonSchemaForm'
export { sharedModules, type SharedModule } from './shared-modules'
