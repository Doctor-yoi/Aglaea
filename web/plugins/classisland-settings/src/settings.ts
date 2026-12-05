/**
 * ClassIsland 应用设置（Settings）中适合集中配置的字段。字段名与客户端 Settings.json 一致。
 *
 * 默认设置是一个完整的 Settings 对象：客户端首次启动、尚未完成欢迎向导时拉取并直接作为应用设置，
 * 其中没有出现的字段使用客户端的默认值。
 */
export type SettingFieldType = 'bool' | 'int' | 'number' | 'select' | 'string' | 'date'

export interface SettingField {
  key: string
  label: string
  description?: string
  type: SettingFieldType
  /**
   * 客户端默认值，用于显示。
   */
  defaultValue: unknown
  options?: { value: number, label: string }[]
  min?: number
  max?: number
  step?: number
  unit?: string
}

export interface SettingGroup {
  title: string
  fields: SettingField[]
}

export const settingGroups: SettingGroup[] = [
  {
    title: '常规',
    fields: [
      {
        key: 'IsWelcomeWindowShowed',
        label: '跳过欢迎向导',
        description: '开启后客户端首次启动时不再显示欢迎向导，直接使用这里的设置。',
        type: 'bool',
        defaultValue: false,
      },
      {
        key: 'SingleWeekStartTime',
        label: '单周开始日期',
        description: '单周第一天（通常为周一），用于计算单双周和多周轮换。',
        type: 'date',
        defaultValue: null,
      },
      {
        key: 'ClassPrepareNotifySeconds',
        label: '准备上课提醒提前时间',
        type: 'int',
        defaultValue: 60,
        min: 0,
        max: 3600,
        unit: '秒',
      },
      {
        key: 'UpdateMode',
        label: '更新模式',
        type: 'select',
        defaultValue: 3,
        options: [
          { value: 0, label: '从不自动更新' },
          { value: 1, label: '自动检查更新并通知' },
          { value: 2, label: '自动检查更新并下载' },
          { value: 3, label: '自动检查更新并安装' },
        ],
      },
      { key: 'IsAutoBackupEnabled', label: '自动备份', type: 'bool', defaultValue: true },
      { key: 'IsAutomationEnabled', label: '启用自动化', type: 'bool', defaultValue: false },
    ],
  },
  {
    title: '外观',
    fields: [
      {
        key: 'Theme',
        label: '主题',
        type: 'select',
        defaultValue: 2,
        options: [
          { value: 0, label: '跟随系统' },
          { value: 1, label: '明亮' },
          { value: 2, label: '黑暗' },
        ],
      },
      { key: 'Opacity', label: '背景不透明度', type: 'number', defaultValue: 0.5, min: 0, max: 1, step: 0.05 },
      { key: 'MainWindowBodyFontSize', label: '主界面字号', type: 'number', defaultValue: 16, min: 8, max: 64, step: 1 },
    ],
  },
  {
    title: '窗口',
    fields: [
      {
        key: 'WindowDockingLocation',
        label: '停靠位置',
        type: 'select',
        defaultValue: 1,
        options: [
          { value: 0, label: '左上' },
          { value: 1, label: '中上' },
          { value: 2, label: '右上' },
          { value: 3, label: '左下' },
          { value: 4, label: '中下' },
          { value: 5, label: '右下' },
        ],
      },
      { key: 'WindowDockingOffsetX', label: '水平偏移', type: 'int', defaultValue: 0, min: -10000, max: 10000, unit: 'px' },
      { key: 'WindowDockingOffsetY', label: '垂直偏移', type: 'int', defaultValue: 0, min: -10000, max: 10000, unit: 'px' },
      { key: 'WindowDockingMonitorIndex', label: '显示器序号', type: 'int', defaultValue: 0, min: 0, max: 16 },
      {
        key: 'WindowLayer',
        label: '窗口层级',
        type: 'select',
        defaultValue: 1,
        options: [
          { value: 0, label: '置底' },
          { value: 1, label: '置顶' },
        ],
      },
      { key: 'IsMouseClickingEnabled', label: '启用鼠标点击', type: 'bool', defaultValue: false },
      { key: 'HideOnClass', label: '上课时隐藏', type: 'bool', defaultValue: false },
      { key: 'HideOnFullscreen', label: '有全屏窗口时隐藏', type: 'bool', defaultValue: false },
      { key: 'HideOnMaxWindow', label: '有最大化窗口时隐藏', type: 'bool', defaultValue: false },
    ],
  },
  {
    title: '提醒',
    fields: [
      { key: 'IsNotificationEnabled', label: '启用提醒', type: 'bool', defaultValue: true },
      { key: 'IsClassOffNotificationEnabled', label: '在下课时发出提醒', type: 'bool', defaultValue: true },
      { key: 'IsSpeechEnabled', label: '语音朗读', type: 'bool', defaultValue: true },
      { key: 'IsNotificationSoundEnabled', label: '提醒音效', type: 'bool', defaultValue: true },
      { key: 'IsNotificationEffectEnabled', label: '提醒特效', type: 'bool', defaultValue: true },
      { key: 'IsNotificationTopmostEnabled', label: '提醒时置顶', type: 'bool', defaultValue: true },
    ],
  },
  {
    title: '时间',
    fields: [
      { key: 'IsExactTimeEnabled', label: '使用精确时间', type: 'bool', defaultValue: true },
      { key: 'ExactTimeServer', label: '时间服务器', type: 'string', defaultValue: 'ntp.aliyun.com' },
      { key: 'TimeOffsetSeconds', label: '时间偏移', type: 'number', defaultValue: 0, step: 1, unit: '秒' },
    ],
  },
]

export const knownKeys = new Set(settingGroups.flatMap((g) => g.fields.map((f) => f.key)))

export function defaultLabel(field: SettingField): string {
  const value = field.defaultValue
  if (value === null || value === undefined) {
    return '—'
  }

  if (field.type === 'bool') {
    return value ? '开' : '关'
  }

  if (field.type === 'select') {
    return field.options?.find((o) => o.value === value)?.label ?? String(value)
  }

  return `${String(value)}${field.unit ? ` ${field.unit}` : ''}`
}

/**
 * Settings 中的 DateTime 以本地时间保存，形如 `2026-09-01T00:00:00`。
 */
export function dateToSetting(ts: number): string {
  const d = new Date(ts)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T00:00:00`
}

export function settingToDate(value: unknown): number | null {
  if (typeof value !== 'string') {
    return null
  }

  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value)
  return m ? new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3])).getTime() : null
}
