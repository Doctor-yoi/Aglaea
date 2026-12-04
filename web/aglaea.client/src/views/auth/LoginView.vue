<script setup lang="ts">
import type { FormInst, FormRules } from 'naive-ui'

import { getSafeRedirect, useAuthStore } from '@/stores/auth'
import { getErrorMessage, isApiError } from '@/utils/errors'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()

const formRef = ref<FormInst | null>(null)
const step = ref<'credentials' | 'twoFactor'>('credentials')
const useRecoveryCode = ref(false)
const submitting = ref(false)
const errorMessage = ref('')

const form = reactive({
  userName: '',
  password: '',
  code: [] as string[],
  recoveryCode: '',
})

const rules: FormRules = {
  userName: { required: true, message: '请输入用户名', trigger: 'blur' },
  password: { required: true, message: '请输入密码', trigger: 'blur' },
}

const alert = computed(() => {
  if (errorMessage.value) {
    return { type: 'error' as const, text: errorMessage.value }
  }

  return auth.sessionEndReason === 'expired' ? { type: 'warning' as const, text: '登录已过期，请重新登录。' } : null
})

const codeValue = computed(() => form.code.join(''))
const canSubmitTwoFactor = computed(() => useRecoveryCode.value
  ? form.recoveryCode.trim().length > 0
  : codeValue.value.length === 6)

async function submit() {
  errorMessage.value = ''
  if (step.value === 'credentials') {
    try {
      await formRef.value?.validate()
    } catch {
      return
    }
  }

  submitting.value = true
  try {
    const twoFactor = step.value === 'twoFactor'
    await auth.login({
      userName: form.userName,
      password: form.password,
      twoFactorCode: twoFactor && !useRecoveryCode.value ? codeValue.value : undefined,
      twoFactorRecoveryCode: twoFactor && useRecoveryCode.value ? form.recoveryCode : undefined,
    })
    await router.replace(getSafeRedirect(route.query.redirect))
  } catch (error) {
    if (isApiError(error, 'requires_two_factor')) {
      step.value = 'twoFactor'
      return
    }

    if (isApiError(error, 'invalid_two_factor_code')) {
      form.code = []
    } else if (step.value === 'twoFactor') {
      // 密码错误、账户锁定或停用：回到第一步。
      backToCredentials()
    }

    errorMessage.value = getErrorMessage(error, '登录失败，请稍后重试。')
  } finally {
    submitting.value = false
  }
}

function backToCredentials() {
  step.value = 'credentials'
  form.code = []
  form.recoveryCode = ''
  useRecoveryCode.value = false
}

watch(codeValue, (value) => {
  if (value.length === 6 && !submitting.value) {
    void submit()
  }
})
</script>

<template>
  <div>
    <h1 class="mb-6 text-xl font-semibold">{{ step === 'credentials' ? '登录 Aglaea' : '两步验证' }}</h1>

    <n-alert v-if="alert" :type="alert.type" :show-icon="false" class="mb-5">{{ alert.text }}</n-alert>

    <n-form v-if="step === 'credentials'" ref="formRef" :model="form" :rules="rules" :show-label="false" @submit.prevent="submit">
      <n-form-item path="userName">
        <n-input v-model:value="form.userName" placeholder="用户名" autocomplete="username" :input-props="{ autofocus: true }" />
      </n-form-item>
      <n-form-item path="password">
        <n-input v-model:value="form.password" type="password" show-password-on="click" placeholder="密码" autocomplete="current-password" />
      </n-form-item>
      <n-button type="primary" attr-type="submit" block :loading="submitting">登录</n-button>
    </n-form>

    <n-form v-else :show-label="false" @submit.prevent="submit">
      <n-form-item :show-feedback="false">
        <n-input-otp v-if="!useRecoveryCode" v-model:value="form.code" :length="6" block :disabled="submitting" />
        <n-input v-else v-model:value="form.recoveryCode" placeholder="恢复代码" autocomplete="one-time-code" />
      </n-form-item>
      <n-button class="mt-5" type="primary" attr-type="submit" block :disabled="!canSubmitTwoFactor" :loading="submitting">
        验证
      </n-button>
      <div class="mt-4 flex justify-between">
        <n-button text size="small" @click="backToCredentials">返回</n-button>
        <n-button text size="small" @click="useRecoveryCode = !useRecoveryCode; errorMessage = ''">
          {{ useRecoveryCode ? '使用验证码' : '使用恢复代码' }}
        </n-button>
      </div>
    </n-form>
  </div>
</template>
