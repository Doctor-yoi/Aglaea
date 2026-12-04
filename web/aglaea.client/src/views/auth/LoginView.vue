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

const notice = computed(() => auth.sessionEndReason === 'expired' && !errorMessage.value
  ? '登录已过期或已在其它地方退出，请重新登录。'
  : '')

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
    await auth.login({
      userName: form.userName,
      password: form.password,
      twoFactorCode: step.value === 'twoFactor' && !useRecoveryCode.value ? codeValue.value : undefined,
      twoFactorRecoveryCode: step.value === 'twoFactor' && useRecoveryCode.value ? form.recoveryCode : undefined,
    })
    await router.replace(getSafeRedirect(route.query.redirect))
  } catch (error) {
    if (isApiError(error, 'requires_two_factor')) {
      step.value = 'twoFactor'
      return
    }

    if (isApiError(error, 'invalid_two_factor_code')) {
      form.code = []
    }

    if (isApiError(error, 'invalid_credentials') || isApiError(error, 'locked_out')
      || isApiError(error, 'account_disabled')) {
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

function toggleRecoveryCode() {
  useRecoveryCode.value = !useRecoveryCode.value
  errorMessage.value = ''
}

watch(codeValue, (value) => {
  if (value.length === 6 && !submitting.value) {
    void submit()
  }
})
</script>

<template>
  <div>
    <template v-if="step === 'credentials'">
      <h2 class="text-2xl font-semibold">登录</h2>
      <p class="mt-2 text-sm text-fg-3">使用管理员分配的账户登录 Aglaea 集控。</p>
    </template>
    <template v-else>
      <h2 class="text-2xl font-semibold">两步验证</h2>
      <p class="mt-2 text-sm text-fg-3">
        {{ useRecoveryCode ? '请输入一个未使用过的恢复代码。每个恢复代码只能使用一次。' : '请打开验证器应用，输入显示的 6 位验证码。' }}
      </p>
    </template>

    <n-alert v-if="errorMessage" type="error" class="mt-6" :show-icon="true">{{ errorMessage }}</n-alert>
    <n-alert v-else-if="notice" type="warning" class="mt-6" :show-icon="true">{{ notice }}</n-alert>

    <n-form
      v-if="step === 'credentials'"
      ref="formRef"
      class="mt-6"
      :model="form"
      :rules="rules"
      size="large"
      @submit.prevent="submit"
    >
      <n-form-item label="用户名" path="userName">
        <n-input v-model:value="form.userName" placeholder="用户名" autocomplete="username" :input-props="{ autofocus: true }" />
      </n-form-item>
      <n-form-item label="密码" path="password">
        <n-input
          v-model:value="form.password"
          type="password"
          show-password-on="click"
          placeholder="密码"
          autocomplete="current-password"
        />
      </n-form-item>
      <n-button type="primary" attr-type="submit" block size="large" :loading="submitting">登录</n-button>
    </n-form>

    <n-form v-else class="mt-6" size="large" @submit.prevent="submit">
      <n-form-item v-if="!useRecoveryCode" label="验证码" :show-feedback="false">
        <n-input-otp v-model:value="form.code" :length="6" block :disabled="submitting" />
      </n-form-item>
      <n-form-item v-else label="恢复代码" :show-feedback="false">
        <n-input v-model:value="form.recoveryCode" placeholder="XXXXX-XXXXX" autocomplete="one-time-code" />
      </n-form-item>
      <n-button
        class="mt-6"
        type="primary"
        attr-type="submit"
        block
        size="large"
        :disabled="!canSubmitTwoFactor"
        :loading="submitting"
      >
        验证并登录
      </n-button>
      <div class="mt-4 flex items-center justify-between text-sm">
        <n-button text @click="backToCredentials">返回</n-button>
        <n-button text type="primary" @click="toggleRecoveryCode">
          {{ useRecoveryCode ? '使用验证器应用' : '无法使用验证器？使用恢复代码' }}
        </n-button>
      </div>
    </n-form>

    <p class="mt-10 text-xs leading-relaxed text-fg-3">
      忘记密码或丢失验证器设备时，请联系系统管理员重置。
    </p>
  </div>
</template>
