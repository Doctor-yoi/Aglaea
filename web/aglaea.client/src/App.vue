<script setup lang="ts">
import { darkTheme, dateZhCN, zhCN } from 'naive-ui'

import { themeOverrides } from '@/theme'
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()

// 字段已有标签，去掉“请输入”“请选择”等默认占位文字。
const locale = {
  ...zhCN,
  Input: { ...zhCN.Input, placeholder: '' },
  InputNumber: { ...zhCN.InputNumber, placeholder: '' },
  Select: { ...zhCN.Select, placeholder: '' },
}
</script>

<template>
  <n-config-provider
    class="h-full"
    :theme="themeStore.isDark ? darkTheme : null"
    :theme-overrides="themeOverrides"
    :locale="locale"
    :date-locale="dateZhCN"
  >
    <n-global-style />
    <n-loading-bar-provider>
      <n-dialog-provider>
        <n-notification-provider>
          <n-message-provider>
            <n-modal-provider>
              <n-element tag="div" class="h-full">
                <router-view />
              </n-element>
            </n-modal-provider>
          </n-message-provider>
        </n-notification-provider>
      </n-dialog-provider>
    </n-loading-bar-provider>
  </n-config-provider>
</template>
