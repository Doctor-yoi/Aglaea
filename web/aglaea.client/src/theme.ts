import type { GlobalThemeOverrides } from 'naive-ui'

export const brandColors = {
  // Naive UI 在 JS 中推导组件颜色，这里必须是 seemly 可以解析的颜色值，而不是 CSS 变量。
  primary: '#d9a43b',
  primaryHover: '#e6b858',
  primaryPressed: '#b9862a',
  primaryText: '#2b1d05',
} as const

export const themeOverrides: GlobalThemeOverrides = {
  common: {
    primaryColor: brandColors.primary,
    primaryColorHover: brandColors.primaryHover,
    primaryColorPressed: brandColors.primaryPressed,
    primaryColorSuppl: brandColors.primary,
  },
  Button: {
    textColorPrimary: brandColors.primaryText,
    textColorHoverPrimary: brandColors.primaryText,
    textColorPressedPrimary: brandColors.primaryText,
    textColorFocusPrimary: brandColors.primaryText,
  },
}
