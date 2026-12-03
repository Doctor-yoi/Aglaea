export type ThemeMode = 'system' | 'light' | 'dark'

const storageKey = 'aglaea-theme'

function isThemeMode(value: string | null): value is ThemeMode {
  return value === 'system' || value === 'light' || value === 'dark'
}

function getStoredMode(): ThemeMode {
  if (typeof window === 'undefined') {
    return 'system'
  }

  const storedMode = window.localStorage.getItem(storageKey)
  return isThemeMode(storedMode) ? storedMode : 'system'
}

export const useThemeStore = defineStore('theme', () => {
  const mediaQuery = typeof window === 'undefined'
    ? null
    : window.matchMedia('(prefers-color-scheme: dark)')
  const mode = ref<ThemeMode>(getStoredMode())
  const systemDark = ref(mediaQuery?.matches ?? false)
  const isDark = computed(() => mode.value === 'dark' || (mode.value === 'system' && systemDark.value))

  mediaQuery?.addEventListener('change', (event) => {
    systemDark.value = event.matches
  })

  watch(mode, (value) => {
    window.localStorage.setItem(storageKey, value)
  })

  function setMode(value: ThemeMode) {
    mode.value = value
  }

  return {
    mode,
    isDark,
    setMode,
  }
})
