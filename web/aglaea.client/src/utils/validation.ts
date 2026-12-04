import type { FormItemRule } from 'naive-ui'

/**
 * 与服务器的密码策略一致：至少 8 个字符，包含数字和小写字母。
 */
export const passwordRules: FormItemRule[] = [
  { required: true, message: '请输入密码', trigger: 'blur' },
  { min: 8, message: '密码至少需要 8 个字符', trigger: 'blur' },
  { pattern: /\d/, message: '密码必须包含至少一个数字', trigger: 'blur' },
  { pattern: /[a-z]/, message: '密码必须包含至少一个小写字母', trigger: 'blur' },
]

export const passwordPlaceholder = '至少 8 个字符，包含数字和小写字母'

export const userNameRules: FormItemRule[] = [
  { required: true, message: '请输入用户名', trigger: 'blur' },
  { pattern: /^[A-Za-z0-9\-._@+]+$/, message: '用户名只能包含字母、数字以及 - . _ @ +', trigger: 'blur' },
]

/**
 * 校验两次输入的密码一致。
 */
export function confirmPasswordRule(getPassword: () => string): FormItemRule {
  return {
    required: true,
    trigger: ['blur', 'input'],
    validator: (_rule: FormItemRule, value: string) => {
      if (!value) {
        return new Error('请再次输入密码')
      }

      return value === getPassword() || new Error('两次输入的密码不一致')
    },
  }
}
