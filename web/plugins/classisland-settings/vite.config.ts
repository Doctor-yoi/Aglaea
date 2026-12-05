import vue from '@vitejs/plugin-vue'
import { aglaeaPlugin } from 'aglaea-web-sdk/vite'
import { defineConfig } from 'vite'

export default defineConfig({ plugins: [vue(), aglaeaPlugin()] })
