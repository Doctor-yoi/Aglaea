import type { AlovaGenerics, Method } from 'alova'

import { endSession, getAccessToken, refreshSession } from '@/services/session'

/**
 * 请求的附加选项，放在 alova 的 `meta` 中。
 */
export interface RequestMeta {
  /**
   * 匿名请求：不附加访问令牌，收到 401 时也不刷新令牌。
   */
  anonymous?: boolean
  /**
   * 响应为文件。
   */
  blob?: boolean
  /**
   * 已经因 401 重试过一次。
   */
  retried?: boolean
}

/**
 * 服务器返回的 ProblemDetails。
 */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  errors?: Record<string, string[]>
  [key: string]: unknown
}

/**
 * API 请求失败。
 */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly problem: ProblemDetails = {},
  ) {
    super(problem.title || `请求失败（${status}）`)
    this.name = 'ApiError'
  }

  /**
   * ProblemDetails 中的 `code` 扩展字段，如 `access_denied`。
   */
  get code() {
    return this.problem.code
  }
}

type AnyMethod = Method<AlovaGenerics>

function metaOf(method: AnyMethod): RequestMeta {
  return (method.meta ?? {}) as RequestMeta
}

export async function handleRequest(method: AnyMethod) {
  if (metaOf(method).anonymous) {
    return
  }

  const token = await getAccessToken()
  if (token) {
    method.config.headers = { ...method.config.headers, Authorization: `Bearer ${token}` }
  }
}

async function readProblem(response: Response): Promise<ProblemDetails> {
  const text = await response.text().catch(() => '')
  if (!text) {
    return {}
  }

  try {
    const value = JSON.parse(text) as unknown
    return value && typeof value === 'object' ? value as ProblemDetails : { title: String(value) }
  } catch {
    return { detail: text }
  }
}

export async function handleResponse(response: Response, method: AnyMethod) {
  const meta = metaOf(method)
  if (response.status === 401 && !meta.anonymous && !meta.retried) {
    let refreshed = false
    try {
      refreshed = await refreshSession()
    } catch {
      // 网络错误：按原始的 401 处理。
    }

    if (refreshed) {
      method.meta = { ...meta, retried: true } satisfies RequestMeta
      return method.send(true)
    }
  }

  if (!response.ok) {
    const problem = await readProblem(response)
    if (response.status === 401 && !meta.anonymous) {
      endSession('expired')
    }

    throw new ApiError(response.status, problem)
  }

  if (meta.blob) {
    return response.blob()
  }

  if (response.status === 204 || response.headers.get('content-length') === '0') {
    return null
  }

  const text = await response.text()
  if (!text) {
    return null
  }

  const contentType = response.headers.get('content-type') ?? ''
  return contentType.includes('json') ? JSON.parse(text) : text
}

export function handleTransportError(error: unknown): never {
  if (error instanceof ApiError) {
    throw error
  }

  throw new ApiError(0, { title: '无法连接到服务器，请检查网络后重试。', detail: String(error) })
}
