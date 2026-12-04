<script setup lang="ts">
import type { FormInst, FormRules } from 'naive-ui'

import type { TwoFactorSetup, TwoFactorStatus } from '@/api/components'
import {
  ChangePassword,
  DisableTwoFactor,
  EnableTwoFactor,
  GetTwoFactorStatus,
  RegenerateRecoveryCodes,
  SetupTwoFactor,
} from '@/api/services/Auth'
import PageHeader from '@/components/PageHeader.vue'
import RecoveryCodesModal from '@/components/RecoveryCodesModal.vue'
import { saveSession } from '@/services/session'
import { useAuthStore } from '@/stores/auth'
import { getErrorMessage } from '@/utils/errors'
import { copyText, formatDateTime } from '@/utils/format'
import { confirmPasswordRule, passwordPlaceholder, passwordRules } from '@/utils/validation'

const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()

// 修改密码
const passwordFormRef = ref<FormInst | null>(null)
const passwordForm = reactive({ currentPassword: '', newPassword: '', confirmPassword: '' })
const changingPassword = ref(false)
const passwordFormRules: FormRules = {
  currentPassword: { required: true, message: '请输入当前密码', trigger: 'blur' },
  newPassword: passwordRules,
  confirmPassword: confirmPasswordRule(() => passwordForm.newPassword),
}

async function changePassword() {
  try {
    await passwordFormRef.value?.validate()
  } catch {
    return
  }

  changingPassword.value = true
  try {
    const tokens = await ChangePassword({
      data: { currentPassword: passwordForm.currentPassword, newPassword: passwordForm.newPassword },
    })
    // 修改密码后旧令牌全部失效，服务器为当前设备签发了新令牌。
    if (tokens?.accessToken) {
      saveSession(tokens)
    }

    passwordForm.currentPassword = ''
    passwordForm.newPassword = ''
    passwordForm.confirmPassword = ''
    message.success('密码已修改')
  } catch (error) {
    message.error(getErrorMessage(error, '修改密码失败'))
  } finally {
    changingPassword.value = false
  }
}

// 两步验证
const twoFactor = ref<TwoFactorStatus | null>(null)
const twoFactorLoading = ref(false)
const setupInfo = ref<TwoFactorSetup | null>(null)
const setupCode = ref<string[]>([])
const enabling = ref(false)
const recoveryCodes = ref<string[]>([])
const showRecoveryCodes = ref(false)
const reloginAfterCodes = ref(false)

const formattedKey = computed(() => setupInfo.value?.sharedKey.match(/.{1,4}/g)?.join(' ') ?? '')

async function loadTwoFactor() {
  twoFactorLoading.value = true
  try {
    twoFactor.value = await GetTwoFactorStatus()
  } catch (error) {
    message.error(getErrorMessage(error, '获取两步验证状态失败'))
  } finally {
    twoFactorLoading.value = false
  }
}

async function startSetup() {
  try {
    setupInfo.value = await SetupTwoFactor()
    setupCode.value = []
  } catch (error) {
    message.error(getErrorMessage(error, '生成验证器密钥失败'))
  }
}

async function enableTwoFactor() {
  enabling.value = true
  try {
    const result = await EnableTwoFactor({ data: { code: setupCode.value.join('') } })
    setupInfo.value = null
    recoveryCodes.value = result.codes
    reloginAfterCodes.value = true
    showRecoveryCodes.value = true
  } catch (error) {
    setupCode.value = []
    message.error(getErrorMessage(error, '启用两步验证失败'))
  } finally {
    enabling.value = false
  }
}

async function copyKey() {
  try {
    await copyText(setupInfo.value?.sharedKey ?? '')
    message.success('已复制')
  } catch {
    message.error('复制失败')
  }
}

// 需要输入密码确认的操作
const confirmAction = ref<'disable' | 'regenerate' | null>(null)
const showConfirm = ref(false)
const confirmPassword = ref('')
const confirming = ref(false)

function openConfirm(action: 'disable' | 'regenerate') {
  confirmPassword.value = ''
  confirmAction.value = action
  showConfirm.value = true
}

async function submitConfirm() {
  if (!confirmPassword.value) {
    return
  }

  confirming.value = true
  try {
    if (confirmAction.value === 'disable') {
      await DisableTwoFactor({ data: { password: confirmPassword.value } })
      showConfirm.value = false
      // 停用后当前用户的所有令牌失效。
      dialog.success({
        title: '已停用两步验证',
        content: '请重新登录。',
        positiveText: '重新登录',
        closable: false,
        maskClosable: false,
        onPositiveClick: () => auth.logout(),
      })
    } else if (confirmAction.value === 'regenerate') {
      const result = await RegenerateRecoveryCodes({ data: { password: confirmPassword.value } })
      showConfirm.value = false
      recoveryCodes.value = result.codes
      reloginAfterCodes.value = false
      showRecoveryCodes.value = true
      void loadTwoFactor()
    }
  } catch (error) {
    message.error(getErrorMessage(error))
  } finally {
    confirming.value = false
  }
}

// 由 submitConfirm 在成功后关闭对话框，失败时保留对话框。
function onConfirmPositive() {
  void submitConfirm()
  return false
}

function onRecoveryCodesClosed() {
  if (reloginAfterCodes.value) {
    void auth.logout()
  }
}

onMounted(loadTwoFactor)
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <PageHeader title="个人设置" />

    <section class="settings-section">
      <h2>账户</h2>
      <dl class="grid grid-cols-[8rem_1fr] gap-y-3 text-sm">
        <dt class="text-fg-3">用户名</dt>
        <dd>
          {{ auth.user?.userName }}
          <n-tag v-if="auth.user?.isRoot" size="tiny" :bordered="false" class="ml-1">root</n-tag>
        </dd>
        <dt class="text-fg-3">显示名称</dt>
        <dd>{{ auth.user?.displayName }}</dd>
        <dt class="text-fg-3">上次登录</dt>
        <dd>{{ formatDateTime(auth.user?.lastLoginAt) }}</dd>
      </dl>
    </section>

    <section class="settings-section">
      <h2>密码</h2>
      <n-form
        ref="passwordFormRef"
        :model="passwordForm"
        :rules="passwordFormRules"
        label-placement="left"
        label-width="8rem"
        label-align="left"
        :show-require-mark="false"
        @submit.prevent="changePassword"
      >
        <n-form-item label="当前密码" path="currentPassword">
          <n-input v-model:value="passwordForm.currentPassword" type="password" show-password-on="click" autocomplete="current-password" />
        </n-form-item>
        <n-form-item label="新密码" path="newPassword">
          <n-input v-model:value="passwordForm.newPassword" type="password" show-password-on="click" :placeholder="passwordPlaceholder" autocomplete="new-password" />
        </n-form-item>
        <n-form-item label="确认新密码" path="confirmPassword">
          <n-input v-model:value="passwordForm.confirmPassword" type="password" show-password-on="click" autocomplete="new-password" />
        </n-form-item>
        <div class="pl-32">
          <n-button attr-type="submit" :loading="changingPassword">修改密码</n-button>
        </div>
      </n-form>
    </section>

    <section class="settings-section">
      <h2 class="flex items-center gap-2">
        两步验证
        <n-tag v-if="twoFactor?.enabled" type="success" size="tiny" :bordered="false">已启用</n-tag>
      </h2>
      <n-spin :show="twoFactorLoading">
        <div v-if="twoFactor?.enabled" class="flex flex-wrap items-center gap-2">
          <n-text :type="Number(twoFactor.recoveryCodesLeft) <= 2 ? 'warning' : undefined" class="mr-auto text-sm">
            剩余 {{ twoFactor.recoveryCodesLeft }} 个恢复代码
          </n-text>
          <n-button @click="openConfirm('regenerate')">重新生成恢复代码</n-button>
          <n-button type="error" secondary @click="openConfirm('disable')">停用</n-button>
        </div>

        <div v-else-if="setupInfo" class="flex flex-wrap items-start gap-8">
          <div class="rounded-md bg-white p-2">
            <n-qr-code :value="setupInfo.authenticatorUri" :size="148" :padding="0" error-correction-level="M" />
          </div>
          <div class="flex min-w-60 flex-1 flex-col gap-4">
            <div>
              <div class="text-xs text-fg-3">密钥</div>
              <button type="button" class="mt-1 cursor-pointer border-0 bg-transparent p-0 text-left font-mono text-sm tracking-wider text-inherit" title="复制" @click="copyKey">
                {{ formattedKey }}
              </button>
            </div>
            <div>
              <div class="mb-1 text-xs text-fg-3">验证码</div>
              <n-input-otp v-model:value="setupCode" :length="6" />
            </div>
            <div class="flex gap-2">
              <n-button type="primary" :disabled="setupCode.join('').length !== 6" :loading="enabling" @click="enableTwoFactor">启用</n-button>
              <n-button quaternary @click="setupInfo = null">取消</n-button>
            </div>
          </div>
        </div>

        <n-button v-else-if="twoFactor" @click="startSetup">设置两步验证</n-button>
      </n-spin>
    </section>

    <n-modal
      v-model:show="showConfirm"
      preset="dialog"
      :title="confirmAction === 'disable' ? '停用两步验证' : '重新生成恢复代码'"
      positive-text="确认"
      negative-text="取消"
      :show-icon="false"
      :loading="confirming"
      @positive-click="onConfirmPositive"
      @negative-click="showConfirm = false"
    >
      <n-input v-model:value="confirmPassword" type="password" show-password-on="click" placeholder="当前密码" @keyup.enter="submitConfirm" />
    </n-modal>

    <RecoveryCodesModal v-model:show="showRecoveryCodes" :codes="recoveryCodes" @closed="onRecoveryCodesClosed" />
  </div>
</template>

<style scoped>
.settings-section {
  padding-block: 1.5rem;
  border-top: 1px solid var(--divider-color);
}

.settings-section h2 {
  margin-bottom: 1rem;
  font-size: 0.875rem;
  font-weight: 600;
}
</style>
