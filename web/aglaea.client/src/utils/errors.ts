import { ApiError } from '@/services/http'

/**
 * ASP.NET Core Identity 校验错误的中文说明（服务器返回的描述为英文）。
 */
const identityErrors: Record<string, string> = {
  PasswordTooShort: '密码至少需要 8 个字符。',
  PasswordRequiresDigit: '密码必须包含至少一个数字。',
  PasswordRequiresLower: '密码必须包含至少一个小写字母。',
  PasswordRequiresUpper: '密码必须包含至少一个大写字母。',
  PasswordRequiresNonAlphanumeric: '密码必须包含至少一个符号。',
  PasswordRequiresUniqueChars: '密码中不同字符的数量不足。',
  DuplicateUserName: '用户名已被使用。',
  InvalidUserName: '用户名无效，只能包含字母、数字以及 - . _ @ +。',
  PasswordMismatch: '密码错误。',
}

const statusMessages: Record<number, string> = {
  0: '无法连接到服务器，请检查网络后重试。',
  400: '请求无效。',
  401: '登录已过期，请重新登录。',
  403: '没有权限执行此操作。',
  404: '请求的对象不存在或已被删除。',
  409: '操作与当前状态冲突，请刷新后重试。',
  413: '上传的文件太大。',
  500: '服务器内部错误，请稍后重试。',
}

/**
 * 把请求错误转换为可以展示给用户的中文说明。
 */
export function getErrorMessage(error: unknown, fallback = '操作失败，请稍后重试。'): string {
  if (error instanceof ApiError) {
    const { problem, status } = error
    if (problem.errors && Object.keys(problem.errors).length > 0) {
      return Object.entries(problem.errors)
        .map(([key, messages]) => identityErrors[key] ?? messages.join(' '))
        .join(' ')
    }

    // 内核与插件返回的 ProblemDetails 标题是中文说明；框架默认的英文标题没有 code 字段。
    if (problem.code && problem.title) {
      return problem.title
    }

    return statusMessages[status] ?? problem.title ?? fallback
  }

  if (error instanceof Error && error.message) {
    return error.message
  }

  return fallback
}

/**
 * 判断错误是否为指定的错误代码。
 */
export function isApiError(error: unknown, code?: string): error is ApiError {
  return error instanceof ApiError && (code === undefined || error.code === code)
}
