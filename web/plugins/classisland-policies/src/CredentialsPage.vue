<script setup lang="ts">
import { ref } from 'vue'
import {
  NAlert, NButton, NCard, NForm, NFormItem, NInput, NModal, NSelect, NSpace, NTable, NTag, useMessage,
} from 'naive-ui'
import { getErrorMessage, request } from 'aglaea-web-sdk'
import { ConfigObjectWorkspace, type ConfigContent } from 'aglaea-classisland-web'

import { authorizeLevelFields, authorizeLevels } from './policy'

const message = useMessage()

const credentialFields = [
  { key: 'UserCredential', label: '用户凭据', level: 1 },
  { key: 'AdminCredential', label: '管理员凭据', level: 2 },
] as const

function createContent(): ConfigContent {
  return {
    UserCredential: '',
    AdminCredential: '',
    ...Object.fromEntries(authorizeLevelFields.map((f) => [f.key, 0])),
  }
}

function normalize(content: ConfigContent): ConfigContent {
  return { ...createContent(), ...content }
}

function validate(content: ConfigContent) {
  for (const credential of credentialFields) {
    const used = authorizeLevelFields.filter((f) => content[f.key] === credential.level)
    if (used.length > 0 && !content[credential.key]) {
      return `“${used.map((f) => f.label).join('、')}”需要${credential.label}，请先设置${credential.label}的密码。`
    }
  }

  return null
}

// 设置密码：服务器按 ClassIsland 的格式生成凭据字符串，不保存密码。
const editing = ref<{ content: ConfigContent, key: string, label: string } | null>(null)
const password = ref('')
const confirm = ref('')
const generating = ref(false)

function openPassword(content: ConfigContent, key: string, label: string) {
  editing.value = { content, key, label }
  password.value = ''
  confirm.value = ''
}

async function applyPassword() {
  if (!editing.value) {
    return false
  }

  if (!password.value) {
    message.warning('请输入密码')
    return false
  }

  if (password.value !== confirm.value) {
    message.warning('两次输入的密码不一致')
    return false
  }

  generating.value = true
  try {
    const result = await request<{ credential: string }>('/api/v1/classisland/credentials/password', {
      method: 'POST',
      body: { password: password.value },
    })
    editing.value.content[editing.value.key] = result.credential
    message.info('已设置，保存后生效')
    editing.value = null
    return true
  } catch (error) {
    message.error(getErrorMessage(error))
    return false
  } finally {
    generating.value = false
  }
}
</script>

<template>
  <ConfigObjectWorkspace
    kind="Credential"
    title="凭据"
    description="设置客户端上各项操作需要的认证。同一客户端获得多个凭据配置时，只使用离客户端最近的一个。"
    :create-content="createContent"
    :normalize="normalize"
    :validate="validate"
  >
    <template #editor="{ content, readonly }">
      <NSpace vertical :size="16">
        <NCard size="small" title="凭据">
          <NAlert type="info" :bordered="false" style="margin-bottom: 12px">
            凭据以密码认证方式下发，客户端进行受保护的操作时需要输入对应的密码。服务器只保存加盐哈希。
          </NAlert>
          <NTable size="small" :bordered="false" :single-line="false">
            <tbody>
              <tr v-for="field in credentialFields" :key="field.key">
                <td style="width: 160px">{{ field.label }}</td>
                <td>
                  <NTag :type="content[field.key] ? 'success' : 'default'" size="small" :bordered="false">
                    {{ content[field.key] ? '已设置密码' : '未设置' }}
                  </NTag>
                </td>
                <td style="width: 200px; text-align: right">
                  <NSpace v-if="!readonly" justify="end" :size="8">
                    <NButton size="small" @click="openPassword(content, field.key, field.label)">
                      {{ content[field.key] ? '修改密码' : '设置密码' }}
                    </NButton>
                    <NButton v-if="content[field.key]" size="small" quaternary type="error"
                             @click="content[field.key] = ''">
                      清除
                    </NButton>
                  </NSpace>
                </td>
              </tr>
            </tbody>
          </NTable>
        </NCard>

        <NCard size="small" title="授权等级">
          <NTable size="small" :bordered="false" :single-line="false">
            <tbody>
              <tr v-for="field in authorizeLevelFields" :key="field.key">
                <td style="width: 160px">{{ field.label }}</td>
                <td>
                  <NSelect
                    :value="(content[field.key] as number) ?? 0"
                    :options="authorizeLevels"
                    :disabled="readonly"
                    size="small"
                    style="max-width: 240px"
                    @update:value="(v: number) => (content[field.key] = v)"
                  />
                </td>
              </tr>
            </tbody>
          </NTable>
        </NCard>
      </NSpace>
    </template>
  </ConfigObjectWorkspace>

  <NModal :show="editing !== null" preset="dialog" :title="`设置${editing?.label ?? ''}密码`"
          positive-text="确定" negative-text="取消" :loading="generating"
          @positive-click="applyPassword" @negative-click="editing = null" @close="editing = null"
          @mask-click="editing = null">
    <NForm label-placement="left" label-width="80" style="margin-top: 12px">
      <NFormItem label="密码">
        <NInput v-model:value="password" type="password" show-password-on="click" maxlength="256" />
      </NFormItem>
      <NFormItem label="确认密码">
        <NInput v-model:value="confirm" type="password" show-password-on="click" maxlength="256"
                @keyup.enter="applyPassword" />
      </NFormItem>
    </NForm>
  </NModal>
</template>
