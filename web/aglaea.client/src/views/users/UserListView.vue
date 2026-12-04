<script setup lang="ts">
import { NButton, NDropdown, NIcon, NTag, NText, type DataTableColumns, type DropdownOption, type FormInst } from 'naive-ui'
import { AddOutline, EllipsisHorizontal } from '@vicons/ionicons5'

import type { UserDto } from '@/api/components'
import {
  CreateUser,
  DeleteUser,
  DisableUser,
  EnableUser,
  ListUsers,
  ResetUserPassword,
  ResetUserTwoFactor,
  UnlockUser,
  UpdateUser,
} from '@/api/services/Users'
import PageHeader from '@/components/PageHeader.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { useAuthStore } from '@/stores/auth'
import { getErrorMessage } from '@/utils/errors'
import { formatRelative } from '@/utils/format'
import { confirmPasswordRule, passwordPlaceholder, passwordRules, userNameRules } from '@/utils/validation'
import RoleAssignmentsPanel from './RoleAssignmentsPanel.vue'

const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()
const { canGlobal } = useAccess()

const users = ref<UserDto[]>([])
const loading = ref(false)
const search = ref('')
const canManage = computed(() => canGlobal(Permissions.UsersManage))

async function load() {
  loading.value = true
  try {
    users.value = await ListUsers()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

const filtered = computed(() => {
  const keyword = search.value.trim().toLowerCase()
  return keyword
    ? users.value.filter((u) => u.userName.toLowerCase().includes(keyword) || u.displayName.toLowerCase().includes(keyword))
    : users.value
})

// 操作
async function perform(action: () => Promise<unknown>, success: string) {
  try {
    await action()
    message.success(success)
    await load()
  } catch (error) {
    message.error(getErrorMessage(error))
  }
}

function confirm(title: string, content: string | undefined, positiveText: string, action: () => Promise<unknown>, success: string) {
  dialog.warning({
    title,
    content,
    positiveText,
    negativeText: '取消',
    onPositiveClick: () => perform(action, success),
  })
}

function menuOf(user: UserDto): DropdownOption[] {
  return [
    { key: 'roles', label: '授权' },
    { key: 'rename', label: '修改显示名称', show: canManage.value },
    { key: 'password', label: '重置密码', show: canManage.value },
    { key: 'unlock', label: '解除锁定', show: canManage.value && user.isLockedOut },
    { key: '2fa', label: '重置两步验证', show: canManage.value && user.twoFactorEnabled },
    { key: 'toggle', label: user.isDisabled ? '启用' : '停用', show: canManage.value },
    { type: 'divider', key: 'd', show: canManage.value },
    { key: 'delete', label: '删除', show: canManage.value, props: { class: 'text-danger!' } },
  ]
}

function onMenu(user: UserDto, key: string) {
  const name = user.userName
  const id = { pathParams: { id: user.id } }
  switch (key) {
    case 'roles':
      openRoles(user)
      break
    case 'rename':
      renameUser.value = user
      renameValue.value = user.displayName
      showRename.value = true
      break
    case 'password':
      openPassword(user)
      break
    case 'unlock':
      void perform(() => UnlockUser(id), '已解除锁定')
      break
    case '2fa':
      confirm(`重置 ${name} 的两步验证`, '该用户下次登录只需密码，并可重新启用两步验证。', '重置', () => ResetUserTwoFactor(id), '已重置两步验证')
      break
    case 'toggle':
      if (user.isDisabled) {
        void perform(() => EnableUser(id), '已启用')
      } else {
        confirm(`停用 ${name}`, '该用户的所有会话会立即失效。', '停用', () => DisableUser(id), '已停用')
      }
      break
    case 'delete':
      confirm(`删除 ${name}`, '此操作无法撤销。', '删除', () => DeleteUser(id), '已删除')
      break
  }
}

const columns = computed<DataTableColumns<UserDto>>(() => [
  {
    title: '用户',
    key: 'userName',
    minWidth: 220,
    render: (u) => h('div', { class: 'flex items-baseline gap-2' }, [
      h('span', u.displayName),
      u.displayName !== u.userName ? h(NText, { depth: 3, class: 'text-xs' }, { default: () => u.userName }) : null,
      u.id === auth.user?.id ? h(NText, { depth: 3, class: 'text-xs' }, { default: () => '（我）' }) : null,
    ]),
  },
  {
    title: '状态',
    key: 'status',
    width: 220,
    render: (u) => {
      const tags = [
        u.isRoot && h(NTag, { size: 'small', bordered: false, type: 'primary' }, { default: () => 'root' }),
        u.isDisabled && h(NTag, { size: 'small', bordered: false }, { default: () => '已停用' }),
        u.isLockedOut && h(NTag, { size: 'small', bordered: false, type: 'warning' }, { default: () => '已锁定' }),
        u.twoFactorEnabled && h(NTag, { size: 'small', bordered: false, type: 'success' }, { default: () => '两步验证' }),
      ].filter(Boolean)
      return h('div', { class: 'flex gap-1.5' }, tags)
    },
  },
  { title: '最后登录', key: 'lastLoginAt', width: 120, render: (u) => formatRelative(u.lastLoginAt, '从未') },
  {
    title: '',
    key: 'actions',
    width: 56,
    render: (u) => u.isRoot || u.id === auth.user?.id
      ? null
      : h(NDropdown, { trigger: 'click', options: menuOf(u), onSelect: (key: string) => onMenu(u, key) }, {
          default: () => h(NButton, { quaternary: true, size: 'small', onClick: (e: MouseEvent) => e.stopPropagation() }, {
            icon: () => h(NIcon, { component: EllipsisHorizontal }),
          }),
        }),
  },
])

function rowProps(user: UserDto) {
  return user.isRoot || user.id === auth.user?.id
    ? {}
    : { class: 'cursor-pointer', onClick: () => openRoles(user) }
}

// 授权
const rolesUser = ref<UserDto | null>(null)
const showRoles = ref(false)

function openRoles(user: UserDto) {
  rolesUser.value = user
  showRoles.value = true
}

// 新建用户
const createFormRef = ref<FormInst | null>(null)
const showCreate = ref(false)
const creating = ref(false)
const createForm = reactive({ userName: '', displayName: '', password: '', confirm: '' })
const createRules = {
  userName: userNameRules,
  password: passwordRules,
  confirm: [confirmPasswordRule(() => createForm.password)],
}

function openCreate() {
  Object.assign(createForm, { userName: '', displayName: '', password: '', confirm: '' })
  showCreate.value = true
}

async function create() {
  try {
    await createFormRef.value?.validate()
  } catch {
    return
  }

  creating.value = true
  try {
    const user = await CreateUser({
      data: {
        userName: createForm.userName.trim(),
        displayName: createForm.displayName.trim() || null,
        password: createForm.password,
      },
    })
    showCreate.value = false
    await load()
    openRoles(user)
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    creating.value = false
  }
}

// 修改显示名称
const renameUser = ref<UserDto | null>(null)
const renameValue = ref('')
const showRename = ref(false)

async function rename() {
  const user = renameUser.value!
  const displayName = renameValue.value.trim() || user.userName
  showRename.value = false
  await perform(() => UpdateUser({ pathParams: { id: user.id }, data: { displayName } }), '已保存')
}

// 重置密码
const passwordFormRef = ref<FormInst | null>(null)
const passwordUser = ref<UserDto | null>(null)
const showPassword = ref(false)
const passwordForm = reactive({ password: '', confirm: '' })
const passwordFormRules = {
  password: passwordRules,
  confirm: [confirmPasswordRule(() => passwordForm.password)],
}

function openPassword(user: UserDto) {
  passwordUser.value = user
  Object.assign(passwordForm, { password: '', confirm: '' })
  showPassword.value = true
}

async function resetPassword() {
  try {
    await passwordFormRef.value?.validate()
  } catch {
    return
  }

  const user = passwordUser.value!
  showPassword.value = false
  await perform(
    () => ResetUserPassword({ pathParams: { id: user.id }, data: { newPassword: passwordForm.password } }),
    '已重置密码，该用户需要重新登录',
  )
}
</script>

<template>
  <div class="mx-auto max-w-5xl">
    <PageHeader title="用户">
      <n-input v-model:value="search" placeholder="搜索" clearable size="small" class="w-48!" />
      <n-button v-if="canManage" type="primary" size="small" @click="openCreate">
        <template #icon><n-icon :component="AddOutline" /></template>
        新建用户
      </n-button>
    </PageHeader>

    <n-data-table
      :columns="columns"
      :data="filtered"
      :loading="loading"
      :row-key="(u: UserDto) => u.id"
      :row-props="rowProps"
      :bordered="false"
      size="small"
    />

    <n-drawer v-model:show="showRoles" :width="440">
      <n-drawer-content v-if="rolesUser" :title="rolesUser.displayName" closable>
        <RoleAssignmentsPanel :user-id="rolesUser.id" />
      </n-drawer-content>
    </n-drawer>

    <n-modal v-model:show="showCreate" preset="card" title="新建用户" class="max-w-md">
      <n-form ref="createFormRef" :model="createForm" :rules="createRules" @submit.prevent="create">
        <n-form-item path="userName" label="用户名">
          <n-input v-model:value="createForm.userName" :input-props="{ autocomplete: 'off' }" maxlength="64" />
        </n-form-item>
        <n-form-item path="displayName" label="显示名称">
          <n-input v-model:value="createForm.displayName" :placeholder="createForm.userName" maxlength="64" />
        </n-form-item>
        <n-form-item path="password" label="初始密码">
          <n-input v-model:value="createForm.password" type="password" show-password-on="click" :placeholder="passwordPlaceholder" :input-props="{ autocomplete: 'new-password' }" />
        </n-form-item>
        <n-form-item path="confirm" label="确认密码">
          <n-input v-model:value="createForm.confirm" type="password" :input-props="{ autocomplete: 'new-password' }" />
        </n-form-item>
        <button type="submit" hidden />
      </n-form>
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showCreate = false">取消</n-button>
          <n-button type="primary" :loading="creating" @click="create">创建</n-button>
        </div>
      </template>
    </n-modal>

    <n-modal v-model:show="showRename" preset="card" title="修改显示名称" class="max-w-md">
      <n-input v-model:value="renameValue" :placeholder="renameUser?.userName" maxlength="64" @keyup.enter="rename" />
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showRename = false">取消</n-button>
          <n-button type="primary" @click="rename">保存</n-button>
        </div>
      </template>
    </n-modal>

    <n-modal v-model:show="showPassword" preset="card" :title="`重置 ${passwordUser?.userName ?? ''} 的密码`" class="max-w-md">
      <n-form ref="passwordFormRef" :model="passwordForm" :rules="passwordFormRules" @submit.prevent="resetPassword">
        <n-form-item path="password" label="新密码">
          <n-input v-model:value="passwordForm.password" type="password" show-password-on="click" :placeholder="passwordPlaceholder" :input-props="{ autocomplete: 'new-password' }" />
        </n-form-item>
        <n-form-item path="confirm" label="确认密码">
          <n-input v-model:value="passwordForm.confirm" type="password" :input-props="{ autocomplete: 'new-password' }" />
        </n-form-item>
        <button type="submit" hidden />
      </n-form>
      <template #footer>
        <div class="flex justify-end gap-2">
          <n-button @click="showPassword = false">取消</n-button>
          <n-button type="primary" @click="resetPassword">重置</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>
