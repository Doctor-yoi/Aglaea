<script setup lang="ts">
import { onMounted } from 'vue'
import { ConfigObjectWorkspace, type ConfigContent } from 'aglaea-classisland-web'

import TimeLayoutEditor from './TimeLayoutEditor.vue'
import {
  normalizeSubject, normalizeTimeLayout, toSeconds, useProfileObjects, type TimeLayout,
} from './profile'

const { items: subjects, load: loadSubjects } = useProfileObjects('Subject', normalizeSubject)
onMounted(() => loadSubjects().catch(() => undefined))

function createContent(): ConfigContent {
  return { Name: '', Layouts: [] }
}

function validate(content: ConfigContent) {
  const layout = content as TimeLayout
  const ranged = layout.Layouts.filter((i) => i.TimeType === 0 || i.TimeType === 1)
    .map((i) => ({ start: toSeconds(i.StartTime), end: toSeconds(i.EndTime) }))
    .sort((a, b) => a.start - b.start)
  if (ranged.some((r) => r.end <= r.start)) {
    return '上课和课间的结束时刻必须晚于开始时刻'
  }

  for (let i = 1; i < ranged.length; i++) {
    if (ranged[i]!.start < ranged[i - 1]!.end) {
      return '上课和课间的时间段不能重叠'
    }
  }

  return null
}

function serialize(content: ConfigContent) {
  const layout = content as TimeLayout
  layout.Layouts.sort((a, b) => toSeconds(a.StartTime) - toSeconds(b.StartTime) || a.TimeType - b.TimeType)
  return layout
}
</script>

<template>
  <ConfigObjectWorkspace
    kind="TimeLayout"
    title="时间表"
    description="课表引用的时间表会随课表自动下发。修改上课节数后，引用它的课表会自动补齐或截断课程。"
    :create-content="createContent"
    :normalize="normalizeTimeLayout"
    :validate="validate"
    :serialize="serialize"
    sync-name
  >
    <template #editor="{ content, readonly }">
      <TimeLayoutEditor :layout="content as TimeLayout" :readonly="readonly" :subjects="subjects" />
    </template>
  </ConfigObjectWorkspace>
</template>
