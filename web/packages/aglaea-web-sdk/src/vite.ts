/**
 * 构建插件前端用的 Vite 辅助函数（只在构建时使用，不在浏览器中导入）。
 *
 * ```ts
 * // vite.config.ts
 * import vue from '@vitejs/plugin-vue'
 * import { defineConfig } from 'vite'
 * import { aglaeaPlugin } from 'aglaea-web-sdk/vite'
 *
 * export default defineConfig({ plugins: [vue(), aglaeaPlugin()] })
 * ```
 */
// 带扩展名：Node 直接加载 vite.config 引用的本文件（类型剥离）时需要。
import { sharedModules } from './shared-modules.ts'

interface OutputAsset {
  type: 'asset'
  fileName: string
  source: string | Uint8Array
}

interface OutputChunk {
  type: 'chunk'
  fileName: string
  isEntry: boolean
  code: string
}

type OutputBundle = Record<string, OutputAsset | OutputChunk>

/**
 * 与 Vite 插件结构兼容的最小类型，避免 SDK 依赖 Vite。
 */
export interface AglaeaVitePlugin {
  name: string
  apply: 'build'
  enforce: 'post'
  config: () => Record<string, unknown>
  generateBundle: (options: unknown, bundle: OutputBundle) => void
}

export interface AglaeaPluginOptions {
  /**
   * 入口文件，默认为 `src/index.ts`。
   */
  entry?: string
  /**
   * 输出目录，默认为 `dist`。
   */
  outDir?: string
}

/**
 * 按插件前端的约定配置构建：
 * - 以库模式输出单个 ES 模块入口 `index.js`；
 * - 把共享模块（vue、naive-ui、aglaea-web-sdk 等）声明为外部依赖；
 * - 把样式（包括单文件组件的 `<style>`）注入到入口模块中。外壳只导入入口模块，不会加载单独的 CSS 文件。
 */
export function aglaeaPlugin(options: AglaeaPluginOptions = {}): AglaeaVitePlugin {
  return {
    name: 'aglaea-plugin',
    apply: 'build',
    enforce: 'post',
    config: () => ({
      build: {
        outDir: options.outDir ?? 'dist',
        lib: { entry: options.entry ?? 'src/index.ts', formats: ['es'], fileName: () => 'index.js' },
        rolldownOptions: { external: [...sharedModules] },
      },
    }),
    generateBundle(_, bundle) {
      const styles = Object.values(bundle).filter(
        (file): file is OutputAsset => file.type === 'asset' && file.fileName.endsWith('.css'))
      if (styles.length === 0) {
        return
      }

      const css = styles
        .map((file) => typeof file.source === 'string' ? file.source : new TextDecoder().decode(file.source))
        .join('\n')
      for (const file of styles) {
        delete bundle[file.fileName]
      }

      const entry = Object.values(bundle).find((file): file is OutputChunk => file.type === 'chunk' && file.isEntry)
      if (entry) {
        entry.code = `(() => { const style = document.createElement('style'); style.textContent = ${JSON.stringify(css)}; `
          + `document.head.appendChild(style) })();\n${entry.code}`
      }
    },
  }
}
