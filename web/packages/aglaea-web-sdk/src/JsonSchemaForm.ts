import { defineComponent, h, ref, type PropType, type VNode } from 'vue'
import {
  NDatePicker,
  NDynamicTags,
  NForm,
  NFormItem,
  NInput,
  NInputNumber,
  NSelect,
  NSwitch,
  type FormInst,
  type FormItemRule,
} from 'naive-ui'

import { applySchemaDefaults, validateSchemaValue, type JsonSchema } from './schema'

type Value = Record<string, unknown>

function optionsOf(schema: JsonSchema) {
  if (schema.oneOf?.length) {
    return schema.oneOf.map((o) => ({ label: o.title ?? String(o.const), value: o.const }))
  }

  return (schema.enum ?? []).map((v) => ({ label: String(v), value: v }))
}

function setIn(target: Value, path: readonly string[], fieldValue: unknown): Value {
  const [head, ...rest] = path
  if (head === undefined) {
    return target
  }

  const child = target[head]
  return {
    ...target,
    [head]: rest.length
      ? setIn(child && typeof child === 'object' ? child as Value : {}, rest, fieldValue)
      : fieldValue,
  }
}

/**
 * 按 JSON Schema 渲染表单，用于插件设置等简单的配置界面。支持的 schema 见 {@link JsonSchema}。
 *
 * ```vue
 * <JsonSchemaForm ref="form" v-model:value="settings" :schema="schema" />
 * <n-button @click="form.validate().then(save)">保存</n-button>
 * ```
 */
export const JsonSchemaForm = defineComponent({
  name: 'JsonSchemaForm',
  props: {
    schema: { type: Object as PropType<JsonSchema>, required: true },
    value: { type: Object as PropType<Value | null>, default: null },
    disabled: { type: Boolean, default: false },
    labelPlacement: { type: String as PropType<'top' | 'left'>, default: 'top' },
  },
  emits: {
    'update:value': (_value: Value) => true,
  },
  setup(props, { emit, expose }) {
    const formRef = ref<FormInst | null>(null)

    function current(): Value {
      return applySchemaDefaults(props.schema, props.value ?? {}) as Value
    }

    function update(path: readonly string[], fieldValue: unknown) {
      emit('update:value', setIn(current(), path, fieldValue))
    }

    expose({
      /**
       * 校验全部字段，失败时抛出异常。
       */
      validate: () => formRef.value?.validate() ?? Promise.resolve(),
      restoreValidation: () => formRef.value?.restoreValidation(),
    })

    function renderInput(schema: JsonSchema, value: unknown, path: readonly string[]): VNode {
      const onUpdate = (v: unknown) => update(path, v)
      const disabled = props.disabled || schema.readOnly
      const placeholder = schema.description ?? ''

      if (schema.enum || schema.oneOf) {
        return h(NSelect, { value: value as string | null, options: optionsOf(schema), disabled, placeholder, clearable: true, onUpdateValue: onUpdate })
      }

      switch (schema.type) {
        case 'boolean':
          return h(NSwitch, { value: Boolean(value), disabled, onUpdateValue: onUpdate })
        case 'number':
        case 'integer':
          return h(NInputNumber, {
            value: typeof value === 'number' ? value : null,
            min: schema.minimum,
            max: schema.maximum,
            step: schema.multipleOf ?? 1,
            precision: schema.type === 'integer' ? 0 : undefined,
            disabled,
            placeholder,
            class: 'w-full',
            onUpdateValue: onUpdate,
          })
        case 'array':
          if (schema.items?.enum || schema.items?.oneOf) {
            return h(NSelect, {
              value: (value as (string | number)[] | undefined) ?? [],
              options: optionsOf(schema.items),
              multiple: true,
              disabled,
              placeholder,
              onUpdateValue: onUpdate,
            })
          }

          return h(NDynamicTags, { value: (value as string[] | undefined) ?? [], disabled, onUpdateValue: onUpdate })
        default:
          if (schema.format === 'date' || schema.format === 'date-time') {
            const isDate = schema.format === 'date'
            return h(NDatePicker, {
              type: isDate ? 'date' : 'datetime',
              value: typeof value === 'string' && value ? new Date(value).getTime() : null,
              clearable: true,
              disabled,
              class: 'w-full',
              onUpdateValue: (v: number | null) => {
                if (v == null) {
                  onUpdate(null)
                } else if (isDate) {
                  const d = new Date(v)
                  onUpdate(`${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`)
                } else {
                  onUpdate(new Date(v).toISOString())
                }
              },
            })
          }

          return h(NInput, {
            value: value == null ? '' : String(value),
            type: schema.format === 'password' ? 'password' : schema['x-widget'] === 'textarea' ? 'textarea' : 'text',
            showPasswordOn: schema.format === 'password' ? 'click' : undefined,
            autosize: schema['x-widget'] === 'textarea' ? { minRows: 3, maxRows: 10 } : undefined,
            maxlength: schema.maxLength,
            disabled,
            placeholder,
            onUpdateValue: (v: string) => onUpdate(v === '' ? null : v),
          })
      }
    }

    function renderFields(schema: JsonSchema, value: Value, path: readonly string[]): VNode[] {
      const required = new Set(schema.required ?? [])
      return Object.entries(schema.properties ?? {}).map(([key, property]) => {
        const fieldPath = [...path, key]
        const fieldValue = value[key]
        if (property.type === 'object') {
          return h('fieldset', { key, class: 'aglaea-schema-group', style: 'border: 0; margin: 0 0 8px; padding: 0' }, [
            h('legend', { style: 'font-weight: 500; margin-bottom: 8px; padding: 0' }, property.title ?? key),
            ...renderFields(property, (fieldValue ?? {}) as Value, fieldPath),
          ])
        }

        const rule: FormItemRule = {
          trigger: ['blur', 'input', 'change'],
          required: required.has(key),
          validator: () => {
            const latest = fieldPath.reduce<unknown>((v, k) => (v as Value | undefined)?.[k], current())
            const error = validateSchemaValue(property, latest, required.has(key))
            return error ? new Error(error) : true
          },
        }

        return h(NFormItem, { key, label: property.title ?? key, path: fieldPath.join('.'), rule }, {
          default: () => renderInput(property, fieldValue, fieldPath),
        })
      })
    }

    return () => {
      const value = current()
      return h(NForm, {
        ref: formRef,
        model: value,
        labelPlacement: props.labelPlacement,
        labelWidth: props.labelPlacement === 'left' ? 'auto' : undefined,
        disabled: props.disabled,
      }, { default: () => renderFields(props.schema, value, []) })
    }
  },
})

export interface JsonSchemaFormInstance {
  validate: () => Promise<unknown>
  restoreValidation: () => void
}
