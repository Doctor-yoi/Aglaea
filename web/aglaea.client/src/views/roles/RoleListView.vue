<script setup lang="ts">
import { NTag, NText, type DataTableColumns, type FormInst, type FormRules } from 'naive-ui'
import { AddOutline } from '@vicons/ionicons5'

import type { PermissionInfo, RoleDto } from '@/api/components'
import { CreateRole, DeleteRole, ListPermissions, ListRoles, UpdateRole } from '@/api/services/Roles'
import PageHeader from '@/components/PageHeader.vue'
import { Permissions, useAccess } from '@/composables/useAccess'
import { getErrorMessage } from '@/utils/errors'

const message = useMessage()
const dialog = useDialog()
const { canGlobal } = useAccess()

const roles = ref<RoleDto[]>([])
const permissions = ref<PermissionInfo[]>([])
const loading = ref(false)
const canManage = computed(() => canGlobal(Permissions.RolesManage))

async function load() {
  loading.value = true
  try {
    ;[roles.value, permissions.value] = await Promise.all([ListRoles(), ListPermissions()])
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)

const permissionNames = computed(() => new Map(permissions.value.map((p) => [p.id, p.name])))

// 内核权限在前，插件权限按来源分组。
const permissionGroups = computed(() => {
  const groups = new Map<string, PermissionInfo[]>()
  for (const permission of permissions.value) {
    groups.set(permission.source, [...(groups.get(permission.source) ?? []), permission])
  }

  return [...groups.entries()]
    .sort(([a], [b]) => (a === 'kernel' ? -1 : b === 'kernel' ? 1 : a.localeCompare(b)))
    .map(([source, items]) => ({ source, title: source === 'kernel' ? null : `插件 ${source}`, items }))
})

function summary(role: RoleDto) {
  if (role.permissions.includes('*')) {
    return '全部权限'
  }

  return role.permissions.map((p) => permissionNames.value.get(p) ?? p).join('、')
}

const columns = computed<DataTableColumns<RoleDto>>(() => [
  {
    title: '名称',
    key: 'name',
    width: 200,
    render: (r) => h('div', { class: 'flex items-center gap-2' }, [
      h('span', r.name),
      r.isBuiltin ? h(NTag, { size: 'small', bordered: false }, { default: () => '内置' }) : null,
    ]),
  },
  {
    title: '权限',
    key: 'permissions',
    ellipsis: { tooltip: true },
    render: (r) => summary(r),
  },
  {
    title: '描述',
    key: 'description',
    width: 240,
    ellipsis: { tooltip: true },
    render: (r) => r.description ? h(NText, { depth: 3 }, { default: () => r.description }) : '',
  },
])

// 编辑
const formRef = ref<FormInst | null>(null)
const editing = ref<RoleDto | null>(null)
const show = ref(false)
const saving = ref(false)
const form = reactive({ name: '', description: '', permissions: [] as string[] })
const rules: FormRules = {
  name: [{ required: true, message: '请输入名称', trigger: 'blur' }],
}
const readonly = computed(() => !canManage.value || !!editing.value?.isBuiltin)

function open(role: RoleDto | null) {
  editing.value = role
  form.name = role?.name ?? ''
  form.description = role?.description ?? ''
  form.permissions = role ? [...role.permissions] : []
  show.value = true
}

async function save() {
  try {
    await formRef.value?.validate()
  } catch {
    return
  }

  saving.value = true
  const data = { name: form.name.trim(), description: form.description.trim() || null, permissions: form.permissions }
  try {
    if (editing.value) {
      await UpdateRole({ pathParams: { id: editing.value.id }, data })
    } else {
      await CreateRole({ data })
    }

    show.value = false
    message.success('已保存')
    await load()
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    saving.value = false
  }
}

function remove() {
  const role = editing.value!
  dialog.warning({
    title: `删除角色 ${role.name}`,
    content: '仍被授予给用户的角色不能删除。',
    positiveText: '删除',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await DeleteRole({ pathParams: { id: role.id } })
        show.value = false
        message.success('已删除')
        await load()
      } catch (error) {
        message.error(getErrorMessage(error))
      }
    },
  })
}
</script>

<template>
  <div class="mx-auto max-w-5xl">
    <PageHeader title="角色">
      <n-button v-if="canManage" type="primary" size="small" @click="open(null)">
        <template #icon><n-icon :component="AddOutline" /></template>
        新建角色
      </n-button>
    </PageHeader>

    <n-data-table
      :columns="columns"
      :data="roles"
      :loading="loading"
      :row-key="(r: RoleDto) => r.id"
      :row-props="(r: RoleDto) => ({ class: 'cursor-pointer', onClick: () => open(r) })"
      :bordered="false"
      size="small"
    />

    <n-modal v-model:show="show" preset="card" :title="editing ? editing.name : '新建角色'" class="max-w-xl">
      <n-form ref="formRef" :model="form" :rules="rules" :disabled="readonly" @submit.prevent="save">
        <n-form-item path="name" label="名称">
          <n-input v-model:value="form.name" maxlength="64" />
        </n-form-item>
        <n-form-item path="description" label="描述">
          <n-input v-model:value="form.description" maxlength="256" />
        </n-form-item>
        <n-form-item label="权限" :show-feedback="false">
          <div v-if="form.permissions.includes('*')" class="text-sm">全部权限</div>
          <n-checkbox-group v-else v-model:value="form.permissions" class="w-full">
            <div v-for="group in permissionGroups" :key="group.source" class="mb-3 last:mb-0">
              <div v-if="group.title" class="mb-1.5 text-xs text-fg-3">{{ group.title }}</div>
              <div class="grid grid-cols-2 gap-x-4 gap-y-2">
                <n-checkbox v-for="p in group.items" :key="p.id" :value="p.id" :title="p.description">
                  {{ p.name }}
                  <span v-if="p.isGlobal" class="ml-1 text-xs text-fg-3">全局</span>
                </n-checkbox>
              </div>
            </div>
          </n-checkbox-group>
        </n-form-item>
      </n-form>
      <template #footer>
        <div class="flex items-center gap-2">
          <n-button v-if="editing && !readonly" type="error" quaternary @click="remove">删除</n-button>
          <div class="flex-1" />
          <template v-if="readonly">
            <n-button @click="show = false">关闭</n-button>
          </template>
          <template v-else>
            <n-button @click="show = false">取消</n-button>
            <n-button type="primary" :loading="saving" @click="save">保存</n-button>
          </template>
        </div>
      </template>
    </n-modal>
  </div>
</template>
