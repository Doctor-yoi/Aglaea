/**
 * {@link JsonSchemaForm} 支持的 JSON Schema 子集。
 *
 * - `object`：`properties` 中的字段按顺序显示，`required` 为必填字段；嵌套对象显示为分组。
 * - `string`：`enum` 或 `oneOf: [{ const, title }]` 显示为下拉框；`format` 为 `date`、`date-time`、`password`
 *   时显示对应的输入框；`x-widget: 'textarea'` 显示为多行文本；支持 `minLength`、`maxLength`、`pattern`。
 * - `number`、`integer`：支持 `minimum`、`maximum`、`multipleOf`（作为步长）。
 * - `boolean`：开关。
 * - `array`：`items` 为带 `enum` 的字符串时显示为多选，否则为标签输入（字符串数组）。
 *
 * `title` 为字段标签，`description` 显示为输入框的占位文字，`default` 为默认值，`readOnly` 为只读。
 */
export interface JsonSchema {
  type?: 'object' | 'string' | 'number' | 'integer' | 'boolean' | 'array'
  title?: string
  description?: string
  default?: unknown
  readOnly?: boolean
  properties?: Record<string, JsonSchema>
  required?: string[]
  enum?: readonly (string | number)[]
  oneOf?: readonly { const: string | number, title?: string }[]
  format?: string
  minLength?: number
  maxLength?: number
  pattern?: string
  minimum?: number
  maximum?: number
  multipleOf?: number
  items?: JsonSchema
  minItems?: number
  maxItems?: number
  'x-widget'?: 'textarea'
}

/**
 * 按 schema 中的 `default` 补全值中缺失的字段。
 */
export function applySchemaDefaults(schema: JsonSchema, value: unknown): unknown {
  if (schema.type === 'object' && schema.properties) {
    const source = value && typeof value === 'object' && !Array.isArray(value)
      ? value as Record<string, unknown>
      : {}
    const result: Record<string, unknown> = { ...source }
    for (const [key, property] of Object.entries(schema.properties)) {
      const filled = applySchemaDefaults(property, source[key])
      if (filled !== undefined) {
        result[key] = filled
      }
    }

    return result
  }

  return value === undefined ? structuredClone(schema.default) : value
}

/**
 * 校验单个值，返回错误说明；通过时返回 null。
 */
export function validateSchemaValue(schema: JsonSchema, value: unknown, required: boolean): string | null {
  const label = schema.title ?? '此项'
  const empty = value === undefined || value === null || value === ''
    || (Array.isArray(value) && value.length === 0)
  if (empty) {
    return required ? `请填写${label}` : null
  }

  switch (schema.type) {
    case 'string': {
      const text = String(value)
      if (schema.minLength != null && text.length < schema.minLength) {
        return `${label}至少需要 ${schema.minLength} 个字符`
      }

      if (schema.maxLength != null && text.length > schema.maxLength) {
        return `${label}不能超过 ${schema.maxLength} 个字符`
      }

      if (schema.pattern && !new RegExp(schema.pattern, 'u').test(text)) {
        return `${label}格式不正确`
      }

      return null
    }

    case 'number':
    case 'integer': {
      const number = Number(value)
      if (Number.isNaN(number) || (schema.type === 'integer' && !Number.isInteger(number))) {
        return `${label}必须是${schema.type === 'integer' ? '整数' : '数字'}`
      }

      if (schema.minimum != null && number < schema.minimum) {
        return `${label}不能小于 ${schema.minimum}`
      }

      if (schema.maximum != null && number > schema.maximum) {
        return `${label}不能大于 ${schema.maximum}`
      }

      return null
    }

    case 'array': {
      const length = Array.isArray(value) ? value.length : 0
      if (schema.minItems != null && length < schema.minItems) {
        return `${label}至少需要 ${schema.minItems} 项`
      }

      if (schema.maxItems != null && length > schema.maxItems) {
        return `${label}最多 ${schema.maxItems} 项`
      }

      return null
    }

    default:
      return null
  }
}
