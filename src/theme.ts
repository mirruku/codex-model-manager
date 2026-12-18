export const DEFAULT_ACCENT = '#5b8def'

export const PRESET_ACCENTS = [
  { name: '蓝', value: '#5b8def' },
  { name: '青', value: '#43c6b8' },
  { name: '绿', value: '#55c878' },
  { name: '紫', value: '#a78bfa' },
  { name: '粉', value: '#f2789a' },
  { name: '灰蓝', value: '#94a3b8' },
] as const

const ACCENT_STORAGE_KEY = 'codex-model-manager.accent'
const SURFACE = '#232628'
const INK_DARK = '#11151a'
const INK_LIGHT = '#ffffff'

function clamp(value: number): number {
  return Math.max(0, Math.min(255, Math.round(value)))
}

function rgbFromHex(hex: string): [number, number, number] {
  return [
    Number.parseInt(hex.slice(1, 3), 16),
    Number.parseInt(hex.slice(3, 5), 16),
    Number.parseInt(hex.slice(5, 7), 16),
  ]
}

function hexFromRgb(red: number, green: number, blue: number): string {
  return `#${[red, green, blue]
    .map(channel => clamp(channel).toString(16).padStart(2, '0'))
    .join('')}`
}

function mix(left: string, right: string, amount: number): string {
  const [leftRed, leftGreen, leftBlue] = rgbFromHex(left)
  const [rightRed, rightGreen, rightBlue] = rgbFromHex(right)
  return hexFromRgb(
    leftRed + (rightRed - leftRed) * amount,
    leftGreen + (rightGreen - leftGreen) * amount,
    leftBlue + (rightBlue - leftBlue) * amount,
  )
}

function channelLuminance(channel: number): number {
  const value = channel / 255
  return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
}

function luminance(hex: string): number {
  const [red, green, blue] = rgbFromHex(hex)
  return 0.2126 * channelLuminance(red) + 0.7152 * channelLuminance(green) + 0.0722 * channelLuminance(blue)
}

function contrast(left: string, right: string): number {
  const brighter = Math.max(luminance(left), luminance(right))
  const darker = Math.min(luminance(left), luminance(right))
  return (brighter + 0.05) / (darker + 0.05)
}

export function normalizeAccent(input: string | null | undefined): string | null {
  if (typeof input !== 'string') return null
  let value = input.trim().toLowerCase()
  if (value.startsWith('#')) value = value.slice(1)
  if (/^[0-9a-f]{3}$/.test(value)) {
    value = value.split('').map(character => character + character).join('')
  }
  return /^[0-9a-f]{6}$/.test(value) ? `#${value}` : null
}

export function accentVariables(input: string): Record<string, string> {
  const accent = normalizeAccent(input) ?? DEFAULT_ACCENT
  const [red, green, blue] = rgbFromHex(accent)
  const ink = contrast(accent, INK_DARK) >= contrast(accent, INK_LIGHT) ? INK_DARK : INK_LIGHT
  const hover = ink === INK_LIGHT
    ? mix(accent, '#000000', 0.12)
    : mix(accent, '#ffffff', 0.12)
  let soft = accent
  for (let step = 0; step <= 18; step += 1) {
    soft = mix(accent, '#ffffff', step * 0.05)
    if (contrast(soft, SURFACE) >= 5.2) break
  }
  return {
    '--accent': accent,
    '--accent-rgb': `${red}, ${green}, ${blue}`,
    '--accent-hover': hover,
    '--accent-ink': ink,
    '--accent-soft': soft,
  }
}

export function applyAccent(input: string): string {
  const accent = normalizeAccent(input) ?? DEFAULT_ACCENT
  for (const [name, value] of Object.entries(accentVariables(accent))) {
    document.documentElement.style.setProperty(name, value)
  }
  return accent
}

export function loadAccent(): string {
  try {
    return normalizeAccent(window.localStorage.getItem(ACCENT_STORAGE_KEY)) ?? DEFAULT_ACCENT
  } catch {
    return DEFAULT_ACCENT
  }
}

export function saveAccent(input: string): void {
  const accent = normalizeAccent(input) ?? DEFAULT_ACCENT
  try {
    window.localStorage.setItem(ACCENT_STORAGE_KEY, accent)
  } catch {
    // The color still applies for this session when storage is unavailable.
  }
}
