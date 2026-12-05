<script setup lang="ts">
import { ref, watch } from 'vue'
import { NModal, NSpin, useMessage } from 'naive-ui'
import { getErrorMessage } from 'aglaea-web-sdk'
import { AssignmentPanel, configApi, type ConfigAssignment } from 'aglaea-classisland-web'

const props = defineProps<{ objectId: string | null, title: string }>()
const show = defineModel<boolean>('show', { required: true })

const message = useMessage()
const assignments = ref<ConfigAssignment[]>([])
const loading = ref(false)

async function load() {
  if (!props.objectId) {
    return
  }

  loading.value = true
  try {
    assignments.value = (await configApi.get(props.objectId)).assignments
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

watch(show, (v) => v && load())
</script>

<template>
  <NModal v-model:show="show" preset="card" :title="title" style="width: min(640px, 96vw)">
    <NSpin :show="loading">
      <AssignmentPanel v-if="objectId" :object-id="objectId" :assignments="assignments" @changed="load" />
    </NSpin>
  </NModal>
</template>
