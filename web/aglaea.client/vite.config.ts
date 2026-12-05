import { fileURLToPath, URL } from 'node:url'
import { env } from 'node:process'

import { readFileSync } from 'node:fs'

import { defineConfig, type Plugin } from 'vite'
import plugin from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import AutoImport from 'unplugin-auto-import/vite'
import Components from 'unplugin-vue-components/vite'
import { NaiveUiResolver } from 'unplugin-vue-components/resolvers'

// 由 Aspire 注入（services__server__http__0），也可以手动指定 AGLAEA_SERVER_URL。
const target = env.AGLAEA_SERVER_URL
  ?? env.services__server__https__0
  ?? env.services__server__http__0
  ?? 'http://localhost:5200'

const { version } = JSON.parse(readFileSync(new URL('./package.json', import.meta.url), 'utf8')) as { version: string }

// 通过 import map 共享给插件前端的模块，见 aglaea-web-sdk/shared-modules。
const sharedModules = ['vue', 'vue-router', 'pinia', 'naive-ui', 'aglaea-web-sdk']

/**
 * 插件前端与外壳共用同一份 Vue、路由与 Naive UI：每个共享模块对应一个只做转导出的入口
 * （src/plugin-host/shared），构建时输出为不带哈希的 /plugin-shared/<模块>.js，并在 index.html 中写入 import map。
 * 开发时 import map 直接指向源文件，由 Vite 转换后与外壳使用的依赖为同一个实例。
 */
function pluginSharedModules(): Plugin {
  let isBuild = false
  return {
    name: 'aglaea-plugin-shared-modules',
    config(_, { command }) {
      isBuild = command === 'build'
      if (!isBuild) {
        return
      }

      return {
        build: {
          rolldownOptions: {
            input: {
              index: fileURLToPath(new URL('./index.html', import.meta.url)),
              ...Object.fromEntries(sharedModules.map((m) => [
                `plugin-shared/${m}`,
                fileURLToPath(new URL(`./src/plugin-host/shared/${m}.ts`, import.meta.url)),
              ])),
            },
            preserveEntrySignatures: 'exports-only',
            output: {
              entryFileNames: (chunk) => chunk.name.startsWith('plugin-shared/') ? '[name].js' : 'assets/[name]-[hash].js',
            },
          },
        },
      }
    },
    transformIndexHtml() {
      const imports = Object.fromEntries(sharedModules.map((m) => [
        m,
        isBuild ? `/plugin-shared/${m}.js` : `/src/plugin-host/shared/${m}.ts`,
      ]))
      return [{
        tag: 'script',
        attrs: { type: 'importmap' },
        children: JSON.stringify({ imports }),
        injectTo: 'head-prepend',
      }]
    },
  }
}

// https://vitejs.dev/config/
export default defineConfig({
  define: {
    __APP_VERSION__: JSON.stringify(version),
  },
  plugins: [
    pluginSharedModules(),
    plugin(),
    tailwindcss(),
    AutoImport({
      imports: [
        'vue',
        'vue-router',
        'pinia',
        { 'naive-ui': ['useDialog', 'useMessage', 'useNotification', 'useLoadingBar', 'useThemeVars'] },
      ],
      dts: 'src/auto-imports.d.ts',
      dtsMode: 'overwrite',
      vueTemplate: true,
      viteOptimizeDeps: true,
    }),
    Components({
      resolvers: [NaiveUiResolver()],
      dts: 'src/components.d.ts',
      syncMode: 'overwrite',
    }),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: parseInt(env.PORT ?? env.DEV_SERVER_PORT ?? '5173'),
    proxy: {
      // /api/v1/realtime 使用 WebSocket。
      '^/api': { target, secure: false, ws: true },
      '^/hubs': { target, secure: false, ws: true },
      '^/plugins-web': { target, secure: false },
      '^/openapi': { target, secure: false },
    },
  },
})
