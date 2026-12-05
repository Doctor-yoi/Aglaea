<script setup lang="ts">
import { NAlert, NCard, NText } from 'naive-ui'
import { ConfigObjectWorkspace, type ConfigContent } from 'aglaea-classisland-web'

function createContent(): ConfigContent {
  return { Name: '', IsGlobal: false }
}
</script>

<template>
  <ConfigObjectWorkspace
    kind="ClassPlanGroup"
    title="课表群"
    description="课表群用于区分不同时期的课表（如考试周、夏令时），客户端上可以切换。课表用到的课表群会随课表自动下发。"
    :create-content="createContent"
    sync-name
  >
    <template #editor>
      <NCard size="small">
        <NAlert type="info" :bordered="false">
          课表群只有名称。在“课表”页面选择课表群后，可以为它创建一周的课表。客户端始终带有“默认”和“全局课表群”，无需在此创建。
        </NAlert>
        <NText depth="3" style="display: block; margin-top: 8px; font-size: 12px">
          一般不需要单独分配课表群。
        </NText>
      </NCard>
    </template>
  </ConfigObjectWorkspace>
</template>
