<script setup lang="ts">
import { ConfigObjectWorkspace, type ConfigContent } from 'aglaea-classisland-web'

import SettingsEditor from './SettingsEditor.vue'

function createContent(): ConfigContent {
  return { IsWelcomeWindowShowed: true }
}
</script>

<template>
  <ConfigObjectWorkspace
    kind="DefaultSettings"
    title="默认设置"
    description="客户端首次启动时使用的应用设置。同一客户端获得多个默认设置时，使用离客户端最近的一个。"
    :create-content="createContent"
  >
    <template #editor="{ content, readonly }">
      <SettingsEditor :content="content" :readonly="readonly" />
    </template>
  </ConfigObjectWorkspace>
</template>
