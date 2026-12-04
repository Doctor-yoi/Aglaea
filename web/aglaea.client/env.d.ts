/// <reference types="vite/client" />

interface ImportMetaEnv {
  readonly VITE_API_BASE_URL?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}

/**
 * Web 外壳版本，由 vite.config.ts 从 package.json 注入。
 */
declare const __APP_VERSION__: string
