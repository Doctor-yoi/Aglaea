# 插件前端

服务端插件可以附带一个前端入口，为 Web 管理平台添加页面、菜单、客户端操作和设置项。

## 入口与加载

在插件清单中声明入口（相对插件目录的 ES 模块）：

```yaml
web:
  entry: web/index.js
```

入口所在目录以 `/plugins-web/<插件 ID>/` 提供。用户登录后，管理平台通过 `GET /api/v1/plugins/web-entries` 获取已加载插件的入口并动态导入，入口模块的默认导出为插件定义。单个插件加载失败不影响其它插件，错误显示在“插件”和“设置”页面中。插件更新后入口地址带上新的版本号，浏览器不会使用旧缓存。

## 共享模块

以下模块由管理平台通过 import map 提供，插件必须把它们声明为外部依赖，运行时与管理平台使用同一个实例（同一个路由、主题和消息提示）：

`vue`、`vue-router`、`pinia`、`naive-ui`、`aglaea-web-sdk`

用 Vite 构建插件前端，`aglaea-web-sdk/vite` 中的 `aglaeaPlugin()` 按约定配置构建：以库模式输出单个入口 `index.js`，
把共享模块声明为外部依赖，并把样式（包括单文件组件的 `<style>`）注入到入口模块中——管理平台只导入入口模块，不会加载单独的 CSS 文件。

```ts
// vite.config.ts
import vue from '@vitejs/plugin-vue'
import { aglaeaPlugin } from 'aglaea-web-sdk/vite'
import { defineConfig } from 'vite'

export default defineConfig({ plugins: [vue(), aglaeaPlugin()] })
```

构建输出位于 `dist`，打包插件时放在插件目录的 `web` 中。内置插件的前端位于 `web/plugins/<名称>`，在 `web` 目录执行
`pnpm -r build` 构建，插件项目通过 `AglaeaPluginWeb` 属性在 .NET 构建时把 `dist` 复制到插件目录的 `web` 中。

样式请使用 Naive UI 组件或插件自带的 CSS（如单文件组件的 scoped 样式）；管理平台的 Tailwind 类名只包含外壳用到的部分，插件不应依赖。反过来，外壳的 Tailwind 工具类是全局生效的，插件自定义的类名不要与之重名（如 `grid`、`flex`、`table`、`hidden`、`container`），否则 scoped 样式之外还会叠加外壳的样式；建议加上插件前缀，如 `pf-table`。

外壳和插件之间传递的数据如果来自响应式对象，不能直接用 `structuredClone`（Vue 的代理对象无法被克隆），请先 `toRaw`，或者对纯 JSON 数据用 `JSON.parse(JSON.stringify(...))`。

## 定义插件

```ts
import { definePlugin, request } from 'aglaea-web-sdk'

export default definePlugin({
  // 页面挂载在 /plugins/<插件 ID>/<path>，permission 为数组时满足任一即可，global 要求授予在根节点上。
  routes: [
    { path: '', component: () => import('./Home.vue'), title: '考勤', permission: 'attendance.read' },
  ],
  menus: [{ label: '考勤', to: '', permission: 'attendance.read' }],

  // 插件新增的客户端能力的显示名称。
  capabilityLabels: { 'attendance.checkin': '签到' },

  // 显示在客户端详情页；batch 为 true 时也出现在客户端列表的批量操作中。
  // 不具备 requires 能力的客户端上禁用并提示“需要客户端支持 … 能力”，批量执行时跳过并列出原因。
  clientActions: [
    {
      id: 'attendance.start',
      label: '开始签到',
      requires: 'attendance.checkin',
      permission: 'clients.manage',
      batch: true,
      run: (clientIds) => request('/api/attendance/start', { method: 'POST', body: { clientIds } }),
    },
    {
      id: 'attendance.remind',
      label: '签到提醒',
      requires: 'attendance.checkin',
      batch: true,
      // 执行前由管理平台按 JSON Schema 显示表单，填写的值作为 run 的第二个参数。
      form: {
        schema: {
          type: 'object',
          required: ['text'],
          properties: { text: { type: 'string', title: '提醒内容', 'x-widget': 'textarea' } },
        },
      },
      run: (clientIds, input) => request('/api/attendance/remind', { method: 'POST', body: { clientIds, ...input } }),
    },
  ],

  // 显示在“设置”页面。提供 schema 时由管理平台渲染表单，也可以提供 component。
  settings: [
    {
      id: 'general',
      title: '考勤设置',
      permission: 'attendance.manage',
      global: true,
      schema: {
        type: 'object',
        required: ['lateMinutes'],
        properties: {
          lateMinutes: { type: 'integer', title: '迟到判定（分钟）', minimum: 1, default: 5 },
          notifyTeacher: { type: 'boolean', title: '通知班主任' },
        },
      },
      load: () => request('/api/attendance/settings'),
      save: (value) => request('/api/attendance/settings', { method: 'PUT', body: value }),
    },
  ],

  setup: ({ basePath }) => console.info('考勤插件页面位于', basePath),
})
```

`clientActions[].run` 返回 `{ failed: [{ clientId, message }] }` 表示部分失败，抛出异常表示全部失败。

## SDK

| 导出 | 说明 |
| --- | --- |
| `request(path, { method, query, body })` | 调用服务器 API，自动附加并刷新访问令牌；失败时抛出带 `status`、`code`、`problem` 的错误 |
| `getErrorMessage(error)` | 把请求错误转换为中文提示 |
| `useCurrentUser()` | 当前用户 |
| `useAccess()` | `can(permission, orgNodeId?)`、`canGlobal(permission)`，只用于界面显示，服务器仍会校验 |
| `useOrg()` | 当前用户可见的组织节点与 `displayPath(id)` |
| `useRealtimeEvent(type, handler)` | 订阅实时事件（`*` 为全部），组件卸载时自动取消 |
| `checkCapabilities`、`partitionByCapability`、`capabilityLabel` | 客户端能力判断与显示名称 |
| `navigate(to)` | 在控制台内跳转，如在客户端操作的 `run` 中打开插件页面 |
| `JsonSchemaForm` | 按 JSON Schema 渲染表单，`v-model:value`，`validate()` 校验 |

`JsonSchemaForm` 支持的 schema：`object`（嵌套对象显示为分组）、`string`（`enum` / `oneOf` 下拉框，`format` 为 `date`、`date-time`、`password`，`x-widget: 'textarea'` 多行）、`number`、`integer`、`boolean`、`array`（带 `enum` 的多选或字符串标签）；`title` 为标签，`description` 为占位文字，支持 `default`、`readOnly`、`required`、`minLength`、`maxLength`、`pattern`、`minimum`、`maximum`、`minItems`、`maxItems`。

插件页面中可以直接使用 `useMessage`、`useDialog` 等 Naive UI 组合式函数，以及 `useRoute`、`useRouter`。
