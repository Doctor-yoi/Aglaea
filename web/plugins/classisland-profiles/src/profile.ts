import { ref } from 'vue'
import { configApi, type ConfigContent, type ConfigKind, type ConfigObjectSummary } from 'aglaea-classisland-web'

/**
 * 客户端内置的“默认”课表群。
 */
export const DefaultGroupId = 'acaf4ef0-e261-4262-b941-34ea93cb4369'
/**
 * 客户端内置的“全局课表群”。
 */
export const GlobalGroupId = '00000000-0000-0000-0000-000000000000'
export const EmptyId = '00000000-0000-0000-0000-000000000000'

export interface Subject extends ConfigContent {
  Name: string
  Initial: string
  TeacherName: string
  IsOutDoor: boolean
}

/**
 * 0 上课，1 课间休息，2 分割线，3 行动。
 */
export type TimeType = 0 | 1 | 2 | 3

export interface TimeLayoutItem extends ConfigContent {
  TimeType: TimeType
  /**
   * `HH:mm:ss`。
   */
  StartTime: string
  EndTime: string
  BreakName: string
  DefaultClassId: string
  IsHideDefault: boolean
}

export interface TimeLayout extends ConfigContent {
  Name: string
  Layouts: TimeLayoutItem[]
}

export interface TimeRule {
  /**
   * 0 周日 … 6 周六。
   */
  WeekDay: number
  /**
   * 0 不轮换；1..WeekCountDivTotal 为轮换中的第几周。
   */
  WeekCountDiv: number
  WeekCountDivTotal: number
}

export interface ClassInfo extends ConfigContent {
  SubjectId: string
}

export interface ClassPlan extends ConfigContent {
  Name: string
  TimeLayoutId: string
  Classes: ClassInfo[]
  TimeRule: TimeRule
  IsEnabled: boolean
  AssociatedGroup: string
}

export interface ClassPlanGroup extends ConfigContent {
  Name: string
}

export const timeTypeLabels: Record<TimeType, string> = { 0: '上课', 1: '课间', 2: '分割线', 3: '行动' }
export const weekDayLabels = ['周日', '周一', '周二', '周三', '周四', '周五', '周六']
/**
 * 按周一开始排列的星期。
 */
export const weekDayOrder = [1, 2, 3, 4, 5, 6, 0]

export function newSubject(name = ''): Subject {
  return { Name: name, Initial: name.slice(0, 1), TeacherName: '', IsOutDoor: false }
}

export function normalizeSubject(c: ConfigContent): Subject {
  return { ...newSubject(), ...c } as Subject
}

export function newTimeLayoutItem(type: TimeType, start: string, end: string): TimeLayoutItem {
  return { TimeType: type, StartTime: start, EndTime: end, BreakName: '', DefaultClassId: EmptyId, IsHideDefault: false }
}

export function normalizeTimeLayout(c: ConfigContent): TimeLayout {
  const layout = { Name: '', ...c } as TimeLayout
  layout.Layouts = (Array.isArray(c.Layouts) ? c.Layouts as ConfigContent[] : []).map((i) => ({
    ...newTimeLayoutItem(0, '00:00:00', '00:00:00'),
    ...i,
    StartTime: normalizeTime(i.StartTime),
    EndTime: normalizeTime(i.EndTime),
  }) as TimeLayoutItem)
  return layout
}

export function newClassPlan(name: string, timeLayoutId: string, weekDay: number, group = DefaultGroupId,
  weekCountDiv = 0, weekCountDivTotal = 2): ClassPlan {
  return {
    Name: name,
    TimeLayoutId: timeLayoutId,
    Classes: [],
    TimeRule: { WeekDay: weekDay, WeekCountDiv: weekCountDiv, WeekCountDivTotal: weekCountDivTotal },
    IsEnabled: true,
    AssociatedGroup: group,
  }
}

export function normalizeClassPlan(c: ConfigContent): ClassPlan {
  const plan = { ...newClassPlan('', EmptyId, 1), ...c } as ClassPlan
  plan.TimeRule = { WeekDay: 1, WeekCountDiv: 0, WeekCountDivTotal: 2, ...(c.TimeRule as Partial<TimeRule> | undefined) }
  plan.Classes = (Array.isArray(c.Classes) ? c.Classes as ConfigContent[] : [])
    .map((x) => ({ SubjectId: EmptyId, ...x }) as ClassInfo)
  return plan
}

/**
 * 时间表中上课的时间点，课表的第 i 节课对应第 i 个。
 */
export function classSlots(layout: TimeLayout | undefined) {
  return (layout?.Layouts ?? []).filter((i) => i.TimeType === 0)
}

/**
 * 把课程数补齐或截断到时间表的上课节数，与客户端的处理一致。
 */
export function alignClasses(plan: ClassPlan, layout: TimeLayout | undefined) {
  if (!layout) {
    return
  }

  const count = classSlots(layout).length
  while (plan.Classes.length < count) {
    plan.Classes.push({ SubjectId: EmptyId })
  }

  plan.Classes.length = count
}

/**
 * 轮换说明，如“单周”“第 3/4 周”。
 */
export function rotationLabel(rule: TimeRule) {
  if (!rule.WeekCountDiv) {
    return ''
  }

  if (rule.WeekCountDivTotal === 2) {
    return rule.WeekCountDiv === 1 ? '单周' : '双周'
  }

  return `第 ${rule.WeekCountDiv}/${rule.WeekCountDivTotal} 周`
}

export function ruleLabel(rule: TimeRule) {
  const rotation = rotationLabel(rule)
  return rotation ? `${weekDayLabels[rule.WeekDay]}（${rotation}）` : weekDayLabels[rule.WeekDay] ?? ''
}

// 时间

/**
 * 把 `H:mm`、`HH:mm`、`HHmm`、`HH:mm:ss` 等写法转换为 `HH:mm:ss`，无效时返回 null。
 */
export function parseTime(text: string): string | null {
  const t = text.trim().replace('：', ':')
  const m = /^(\d{1,2}):?(\d{2})(?::(\d{2}))?$/.exec(t)
  if (!m) {
    return null
  }

  const [h, min, s] = [Number(m[1]), Number(m[2]), Number(m[3] ?? 0)]
  if (h > 23 || min > 59 || s > 59) {
    return null
  }

  return [h, min, s].map((n) => String(n).padStart(2, '0')).join(':')
}

function normalizeTime(value: unknown): string {
  if (typeof value !== 'string') {
    return '00:00:00'
  }

  // TimeSpan 可能带天数或小数秒，如 "1.08:00:00"、"08:00:00.5"。
  const m = /(\d{1,2}):(\d{2}):(\d{2})/.exec(value)
  return m ? `${m[1]!.padStart(2, '0')}:${m[2]}:${m[3]}` : '00:00:00'
}

export function toSeconds(time: string) {
  const [h = 0, m = 0, s = 0] = time.split(':').map(Number)
  return h * 3600 + m * 60 + s
}

export function fromSeconds(total: number) {
  const t = Math.max(0, Math.min(total, 24 * 3600 - 1))
  return [Math.floor(t / 3600), Math.floor((t % 3600) / 60), t % 60].map((n) => String(n).padStart(2, '0')).join(':')
}

export function shortTime(time: string) {
  return time.endsWith(':00') ? time.slice(0, 5) : time
}

// 加载

export interface ProfileObject<T> {
  id: string
  key: string
  name: string
  content: T
}

/**
 * 加载某种档案项的全部对象（含内容）。
 */
export function useProfileObjects<T>(kind: ConfigKind, normalize: (c: ConfigContent) => T) {
  const items = ref<ProfileObject<T>[]>([])
  const loading = ref(false)

  async function load() {
    loading.value = true
    try {
      items.value = (await configApi.list(kind, true)).map((o: ConfigObjectSummary) => ({
        id: o.id,
        key: o.key,
        name: o.name,
        content: normalize(o.content ?? {}),
      }))
    } finally {
      loading.value = false
    }
  }

  return { items, loading, load }
}

export function createProfileObject(kind: ConfigKind, name: string, content: ConfigContent) {
  return configApi.create(kind, name, content)
}
