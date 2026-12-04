<script setup lang="ts">
import type { FormInst, FormRules } from 'naive-ui'

import { useAuthStore } from '@/stores/auth'
import { getErrorMessage, isApiError } from '@/utils/errors'
import {
  confirmPasswordRule,
  passwordPlaceholder,
  passwordRules,
  userNameRules,
} from '@/utils/validation'

const router = useRouter()
const message = useMessage()
const auth = useAuthStore()

const formRef = ref<FormInst | null>(null)
const submitting = ref(false)
const errorMessage = ref('')

const form = reactive({
  setupToken: '',
  userName: 'admin',
  displayName: '',
  password: '',
  confirmPassword: '',
})

const rules: FormRules = {
  setupToken: { required: true, message: '请输入初始化令牌', trigger: 'blur' },
  userName: userNameRules,
  password: passwordRules,
  confirmPassword: confirmPasswordRule(() => form.password),
}

async function submit() {
  errorMessage.value = ''
  try {
    await formRef.value?.validate()
  } catch {
    return
  }

  submitting.value = true
  try {
    await auth.setup(form)
    message.success('初始化完成，已使用 root 账户登录。')
    await router.replace('/')
  } catch (error) {
    if (isApiError(error, 'already_initialized')) {
      message.info('服务器已经初始化，请直接登录。')
      await router.replace({ name: 'login' })
      return
    }

    errorMessage.value = getErrorMessage(error, '初始化失败，请稍后重试。')
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <div>
    <n-tag type="warning" size="small" :bordered="false">首次启动</n-tag>
    <h2 class="mt-3 text-2xl font-semibold">初始化 Aglaea</h2>
    <p class="mt-2 text-sm leading-relaxed text-fg-3">
      创建拥有全部权限的 root 账户。初始化令牌会在服务器启动时输出到日志中（如果配置了
      <n-text code>Aglaea:SetupToken</n-text>，则使用配置的值）。
    </p>

    <n-alert v-if="errorMessage" type="error" class="mt-6" :show-icon="true">{{ errorMessage }}</n-alert>

    <n-form ref="formRef" class="mt-6" :model="form" :rules="rules" @submit.prevent="submit">
      <n-form-item label="初始化令牌" path="setupToken">
        <n-input v-model:value="form.setupToken" placeholder="从服务器日志中复制" autocomplete="off" />
      </n-form-item>
      <n-form-item label="用户名" path="userName">
        <n-input v-model:value="form.userName" autocomplete="username" />
      </n-form-item>
      <n-form-item label="显示名称" path="displayName">
        <n-input v-model:value="form.displayName" placeholder="可选，默认与用户名相同" />
      </n-form-item>
      <n-form-item label="密码" path="password">
        <n-input
          v-model:value="form.password"
          type="password"
          show-password-on="click"
          :placeholder="passwordPlaceholder"
          autocomplete="new-password"
        />
      </n-form-item>
      <n-form-item label="确认密码" path="confirmPassword">
        <n-input
          v-model:value="form.confirmPassword"
          type="password"
          show-password-on="click"
          autocomplete="new-password"
        />
      </n-form-item>
      <n-button type="primary" attr-type="submit" block size="large" :loading="submitting">
        创建 root 账户并登录
      </n-button>
    </n-form>

    <p class="mt-8 text-xs leading-relaxed text-fg-3">
      root 账户不受授权范围限制，也不能被其他管理员管理。建议初始化后为日常管理创建普通账户，并为 root 启用两步验证。
    </p>
  </div>
</template>
