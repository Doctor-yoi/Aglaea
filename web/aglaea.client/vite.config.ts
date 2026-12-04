import { fileURLToPath, URL } from 'node:url'
import { env } from 'node:process'

import { defineConfig } from 'vite'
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

// https://vitejs.dev/config/
export default defineConfig({
  plugins: [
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
