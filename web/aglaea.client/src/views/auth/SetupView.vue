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
    await router.replace('/')
  } catch (error) {
    if (isApiError(error, 'already_initialized')) {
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
    <h1 class="mb-6 text-xl font-semibold">初始化 Aglaea</h1>

    <n-alert v-if="errorMessage" type="error" :show-icon="false" class="mb-5">{{ errorMessage }}</n-alert>

    <n-form ref="formRef" :model="form" :rules="rules" @submit.prevent="submit">
      <n-form-item label="初始化令牌" path="setupToken">
        <n-input v-model:value="form.setupToken" placeholder="见服务器启动日志" autocomplete="off" />
      </n-form-item>
      <n-form-item label="root 用户名" path="userName">
        <n-input v-model:value="form.userName" autocomplete="username" />
      </n-form-item>
      <n-form-item label="显示名称" path="displayName">
        <n-input v-model:value="form.displayName" :placeholder="form.userName || '可选'" />
      </n-form-item>
      <n-form-item label="密码" path="password">
        <n-input v-model:value="form.password" type="password" show-password-on="click" :placeholder="passwordPlaceholder" autocomplete="new-password" />
      </n-form-item>
      <n-form-item label="确认密码" path="confirmPassword">
        <n-input v-model:value="form.confirmPassword" type="password" show-password-on="click" autocomplete="new-password" />
      </n-form-item>
      <n-button type="primary" attr-type="submit" block :loading="submitting">创建并登录</n-button>
    </n-form>
  </div>
</template>
