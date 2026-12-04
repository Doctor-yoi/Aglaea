<script setup lang="ts">
import { CloseOutline } from '@vicons/ionicons5'

import type { RoleAssignmentDto, RoleDto, UserDto } from '@/api/components'
import { CreateRoleAssignment, DeleteRoleAssignment, ListRoleAssignments, ListRoles } from '@/api/services/Roles'
import { ListUsers } from '@/api/services/Users'
import OrgNodeSelect from '@/components/OrgNodeSelect.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { useAuthStore } from '@/stores/auth'
import { useOrgStore } from '@/stores/org'
import { getErrorMessage } from '@/utils/errors'

/**
 * 用户在组织节点上的角色授权。固定 userId 时列出该用户的授权，固定 orgNodeId 时列出该节点上的授权。
 */
const props = defineProps<{ userId?: string, orgNodeId?: string }>()
const emit = defineEmits<{ changed: [] }>()

const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()
const org = useOrgStore()
const { can } = useAccess()

const assignments = ref<RoleAssignmentDto[]>([])
const roles = ref<RoleDto[]>([])
const users = ref<UserDto[]>([])
const loading = ref(false)

async function load() {
  loading.value = true
  try {
    const [list, roleList, userList] = await Promise.all([
      ListRoleAssignments({ params: { userId: props.userId, orgNodeId: props.orgNodeId } }),
      roles.value.length ? Promise.resolve(roles.value) : ListRoles(),
      props.userId || users.value.length ? Promise.resolve(users.value) : ListUsers(),
    ])
    assignments.value = list
    roles.value = roleList
    users.value = userList
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

watch(() => [props.userId, props.orgNodeId], load, { immediate: true })

const sorted = computed(() => [...assignments.value].sort((a, b) =>
  org.displayPath(a.orgNodeId).localeCompare(org.displayPath(b.orgNodeId), 'zh-CN')
  || a.roleName.localeCompare(b.roleName, 'zh-CN')))

// 新增授权
const form = reactive({ userId: null as string | null, roleId: null as string | null, orgNodeId: null as string | null })
const adding = ref(false)

const userOptions = computed(() => users.value
  .filter((u) => !u.isRoot && u.id !== auth.user?.id)
  .map((u) => ({ label: u.displayName === u.userName ? u.userName : `${u.displayName}（${u.userName}）`, value: u.id })))
const roleOptions = computed(() => roles.value.map((r) => ({ label: r.name, value: r.id })))
const canAssignHere = computed(() => props.orgNodeId ? can(Permissions.RolesAssign, props.orgNodeId) : can(Permissions.RolesAssign))
const ready = computed(() => (props.userId || form.userId) && form.roleId && (props.orgNodeId || form.orgNodeId))

async function add() {
  const userId = props.userId ?? form.userId
  const orgNodeId = props.orgNodeId ?? form.orgNodeId
  if (!userId || !form.roleId || !orgNodeId) {
    return
  }

  adding.value = true
  try {
    await CreateRoleAssignment({ data: { userId, roleId: form.roleId, orgNodeId } })
    form.roleId = null
    await load()
    emit('changed')
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    adding.value = false
  }
}

function revoke(assignment: RoleAssignmentDto) {
  dialog.warning({
    title: '撤销授权',
    content: `${assignment.userName} 将失去在 ${org.displayPath(assignment.orgNodeId)} 上的「${assignment.roleName}」角色。`,
    positiveText: '撤销',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await DeleteRoleAssignment({ pathParams: { id: assignment.id } })
        await load()
        emit('changed')
      } catch (error) {
        message.error(getErrorMessage(error))
      }
    },
  })
}
</script>

<template>
  <div>
    <n-spin :show="loading">
      <ul v-if="sorted.length" class="m-0 mb-4 list-none divide-y divide-line p-0">
        <li v-for="a in sorted" :key="a.id" class="group flex items-center gap-3 py-2 text-sm">
          <span class="min-w-0 flex-1 truncate">
            <template v-if="!userId">{{ a.userName }}</template>
            <template v-else>{{ org.displayPath(a.orgNodeId) }}</template>
          </span>
          <span class="shrink-0 text-fg-2">{{ a.roleName }}</span>
          <n-button
            v-if="can(Permissions.RolesAssign, a.orgNodeId) && a.userId !== auth.user?.id"
            quaternary
            circle
            size="tiny"
            title="撤销"
            class="opacity-0 group-hover:opacity-100 focus:opacity-100"
            @click="revoke(a)"
          >
            <template #icon><n-icon :component="CloseOutline" /></template>
          </n-button>
        </li>
      </ul>
      <div v-else-if="!loading" class="mb-4 text-sm text-fg-3">暂无授权</div>
    </n-spin>

    <div v-if="canAssignHere" class="flex flex-wrap gap-2">
      <n-select v-if="!userId" v-model:value="form.userId" :options="userOptions" placeholder="用户" filterable class="min-w-40 flex-1" />
      <OrgNodeSelect
        v-if="!orgNodeId"
        v-model:value="form.orgNodeId"
        :selectable="(n) => can(Permissions.RolesAssign, n.id)"
        placeholder="节点"
        class="min-w-40 flex-1"
      />
      <n-select v-model:value="form.roleId" :options="roleOptions" placeholder="角色" class="min-w-32 flex-1" />
      <n-button type="primary" :disabled="!ready" :loading="adding" @click="add">授予</n-button>
    </div>
  </div>
</template>
