import { defineConfig, type ApiPlugin } from 'wormajs'
import { alova } from 'wormajs/plugin'

const openApiUrl = process.env.WORMA_OPENAPI_URL ?? 'http://localhost:5200/openapi/v1.json'

/**
 * ASP.NET Core 默认允许从字符串读取数字，OpenAPI 文档因此把整数标为 `["integer", "string"]`。
 * 服务器的响应中始终是数字，这里把它们还原为 `integer`/`number`，同时避免 worma 在 additionalProperties
 * 中生成无效的类型（如 `Record<string, integer, string>`）。
 */
function numericTypes(): ApiPlugin {
  const visit = (node: unknown) => {
    if (Array.isArray(node)) {
      node.forEach(visit)
      return
    }

    if (!node || typeof node !== 'object') {
      return
    }

    const schema = node as Record<string, unknown>
    const type = schema.type
    if (Array.isArray(type) && type.includes('string')
      && (type.includes('integer') || type.includes('number'))) {
      const rest = type.filter((t) => t !== 'string')
      schema.type = rest.length === 1 ? rest[0] : rest
      delete schema.pattern
    }

    Object.values(schema).forEach(visit)
  }

  return {
    name: 'aglaea-numeric-types',
    specParsed({ document }) {
      visit(document)
      return document
    },
  }
}

export default defineConfig({
  generator: [
    {
      input: openApiUrl,
      output: 'src/api',
      type: 'typescript',
      serverName: 'Aglaea API',
      plugins: [numericTypes(), alova()],
    },
  ],
})
