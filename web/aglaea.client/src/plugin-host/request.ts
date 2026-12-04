import type { RequestOptions } from 'aglaea-web-sdk'

import { ApiError, type ProblemDetails } from '@/services/http'
import { endSession, getAccessToken, refreshSession } from '@/services/session'

const baseUrl = import.meta.env.VITE_API_BASE_URL ?? ''

function buildUrl(path: string, query: RequestOptions['query']) {
  const url = new URL(baseUrl + path, location.origin)
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined) {
      url.searchParams.set(key, String(value))
    }
  }

  return url.origin === location.origin ? url.pathname + url.search : url.toString()
}

function buildBody(body: unknown): { body?: BodyInit, contentType?: string } {
  if (body === undefined) {
    return {}
  }

  if (body instanceof FormData || body instanceof Blob || typeof body === 'string') {
    return { body }
  }

  return { body: JSON.stringify(body), contentType: 'application/json' }
}

async function parse(response: Response): Promise<unknown> {
  const text = await response.text()
  if (!text) {
    return null
  }

  return response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : text
}

/**
 * 供插件调用服务器 API：附加访问令牌，401 时刷新令牌后重试一次，失败时抛出 {@link ApiError}。
 */
export async function pluginRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const url = buildUrl(path, options.query)
  const { body, contentType } = buildBody(options.body)

  async function send() {
    const token = await getAccessToken()
    const headers: Record<string, string> = { Accept: 'application/json', ...options.headers }
    if (contentType) {
      headers['Content-Type'] = contentType
    }

    if (token) {
      headers.Authorization = `Bearer ${token}`
    }

    try {
      return await fetch(url, { method: options.method ?? 'GET', headers, body, signal: options.signal })
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') {
        throw error
      }

      throw new ApiError(0, { title: '无法连接到服务器，请检查网络后重试。' })
    }
  }

  let response = await send()
  if (response.status === 401 && await refreshSession().catch(() => false)) {
    response = await send()
  }

  if (!response.ok) {
    const problem = await parse(response).catch(() => null)
    if (response.status === 401) {
      endSession('expired')
    }

    throw new ApiError(response.status, (problem && typeof problem === 'object' ? problem : {}) as ProblemDetails)
  }

  return await parse(response) as T
}
