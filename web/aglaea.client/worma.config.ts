import { defineConfig } from 'wormajs'
import { alova } from 'wormajs/plugin'

const openApiUrl = process.env.WORMA_OPENAPI_URL ?? 'http://localhost:5200/openapi/v1.json'

export default defineConfig({
  generator: [
    {
      input: openApiUrl,
      output: 'src/api',
      type: 'typescript',
      serverName: 'Aglaea API',
      plugins: [alova()],
    },
  ],
})
