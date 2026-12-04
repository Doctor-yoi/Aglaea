const dateTimeFormatter = new Intl.DateTimeFormat('zh-CN', {
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hour12: false,
})

const relativeFormatter = new Intl.RelativeTimeFormat('zh-CN', { numeric: 'auto' })

/**
 * 格式化为本地日期时间，如 2026/12/05 09:30:00。
 */
export function formatDateTime(value: string | number | Date | null | undefined, empty = '—') {
  if (value == null || value === '') {
    return empty
  }

  const date = value instanceof Date ? value : new Date(value)
  return Number.isNaN(date.getTime()) ? empty : dateTimeFormatter.format(date)
}

/**
 * 格式化为相对时间，如“3 分钟前”。
 */
export function formatRelative(value: string | number | Date | null | undefined, empty = '—') {
  if (value == null || value === '') {
    return empty
  }

  const date = value instanceof Date ? value : new Date(value)
  const seconds = Math.round((date.getTime() - Date.now()) / 1000)
  const abs = Math.abs(seconds)
  if (abs < 45) {
    return seconds <= 0 ? '刚刚' : '即将'
  }

  if (abs < 3600) {
    return relativeFormatter.format(Math.round(seconds / 60), 'minute')
  }

  if (abs < 86400) {
    return relativeFormatter.format(Math.round(seconds / 3600), 'hour')
  }

  if (abs < 86400 * 30) {
    return relativeFormatter.format(Math.round(seconds / 86400), 'day')
  }

  return formatDateTime(date)
}

/**
 * 格式化字节数，如 15.9 GB。
 */
export function formatBytes(value: number | string | null | undefined, empty = '—') {
  if (value == null || value === '') {
    return empty
  }

  let size = Number(value)
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let unit = 0
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024
    unit++
  }

  return `${size >= 100 || unit === 0 ? Math.round(size) : size.toFixed(1)} ${units[unit]}`
}

/**
 * 格式化持续时间（从指定时间到现在），如“3 天 4 小时”。
 */
export function formatSince(value: string | null | undefined, empty = '—') {
  if (!value) {
    return empty
  }

  const seconds = Math.max(0, Math.floor((Date.now() - new Date(value).getTime()) / 1000))
  const days = Math.floor(seconds / 86400)
  const hours = Math.floor((seconds % 86400) / 3600)
  const minutes = Math.floor((seconds % 3600) / 60)
  if (days > 0) {
    return `${days} 天 ${hours} 小时`
  }

  if (hours > 0) {
    return `${hours} 小时 ${minutes} 分钟`
  }

  return minutes > 0 ? `${minutes} 分钟` : '不到 1 分钟'
}

/**
 * 复制文本到剪贴板。
 */
export async function copyText(text: string) {
  if (navigator.clipboard && window.isSecureContext) {
    await navigator.clipboard.writeText(text)
    return
  }

  // 非安全上下文（如通过 IP 访问的 HTTP 站点）无法使用 Clipboard API。
  const textarea = document.createElement('textarea')
  textarea.value = text
  textarea.style.position = 'fixed'
  textarea.style.opacity = '0'
  document.body.appendChild(textarea)
  textarea.select()
  try {
    if (!document.execCommand('copy')) {
      throw new Error('复制失败')
    }
  } finally {
    textarea.remove()
  }
}
