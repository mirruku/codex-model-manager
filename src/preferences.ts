export type CornerStyle = 'small' | 'medium' | 'large'

export const CORNER_OPTIONS: readonly { value: CornerStyle; label: string }[] = [
  { value: 'small', label: '小' },
  { value: 'medium', label: '中' },
  { value: 'large', label: '大' },
]

const CORNER_STORAGE_KEY = 'codex-model-manager.corners'
const AUTO_ACTIVATE_STORAGE_KEY = 'codex-model-manager.auto-activate'

function isCornerStyle(value: string | null): value is CornerStyle {
  return value === 'small' || value === 'medium' || value === 'large'
}

export function loadCornerStyle(): CornerStyle {
  try {
    const stored = window.localStorage.getItem(CORNER_STORAGE_KEY)
    return isCornerStyle(stored) ? stored : 'medium'
  } catch {
    return 'medium'
  }
}

export function applyCornerStyle(style: CornerStyle): void {
  document.documentElement.dataset.corners = style
}

export function saveCornerStyle(style: CornerStyle): void {
  applyCornerStyle(style)
  try {
    window.localStorage.setItem(CORNER_STORAGE_KEY, style)
  } catch {
    // The corner style still applies for this session when storage is unavailable.
  }
}

export function loadAutoActivate(): boolean {
  try {
    return window.localStorage.getItem(AUTO_ACTIVATE_STORAGE_KEY) === '1'
  } catch {
    return false
  }
}

export function saveAutoActivate(value: boolean): void {
  try {
    window.localStorage.setItem(AUTO_ACTIVATE_STORAGE_KEY, value ? '1' : '0')
  } catch {
    // The switch still applies for this session when storage is unavailable.
  }
}
