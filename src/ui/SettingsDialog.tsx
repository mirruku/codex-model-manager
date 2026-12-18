import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import {
  CORNER_OPTIONS,
  type CornerStyle,
} from '../preferences.ts'
import {
  DEFAULT_ACCENT,
  PRESET_ACCENTS,
  normalizeAccent,
} from '../theme.ts'
import { Switch } from './controls.tsx'
import { XIcon } from './icons.tsx'

export function SettingsDialog({
  accent,
  cornerStyle,
  autoActivate,
  codexHome,
  onAccentChange,
  onCornerStyleChange,
  onAutoActivateChange,
  onOpenConfigFolder,
  onClose,
}: {
  accent: string
  cornerStyle: CornerStyle
  autoActivate: boolean
  codexHome: string
  onAccentChange: (accent: string) => void
  onCornerStyleChange: (style: CornerStyle) => void
  onAutoActivateChange: (value: boolean) => void
  onOpenConfigFolder: () => void
  onClose: () => void
}): ReactNode {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const hexInputRef = useRef<HTMLInputElement>(null)
  const titleId = useId()
  const [hexText, setHexText] = useState(accent.toUpperCase())

  useEffect(() => {
    setHexText(accent.toUpperCase())
  }, [accent])

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return
    if (!dialog.open) dialog.showModal()
    hexInputRef.current?.focus()
    return () => {
      if (dialog.open) dialog.close()
    }
  }, [])

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return
    const cancel = (event: Event) => {
      event.preventDefault()
      onClose()
    }
    dialog.addEventListener('cancel', cancel)
    return () => dialog.removeEventListener('cancel', cancel)
  }, [onClose])

  return createPortal(
    <dialog
      ref={dialogRef}
      className="dialog settings-dialog"
      aria-labelledby={titleId}
      onClick={(event) => {
        if (event.target === dialogRef.current) onClose()
      }}
    >
      <div className="settings-content">
        <div className="settings-header">
          <h2 id={titleId} className="dialog-title">设置</h2>
          <button
            type="button"
            className="icon-button"
            title="关闭设置"
            aria-label="关闭设置"
            onClick={onClose}
          >
            <XIcon size={18} />
          </button>
        </div>

        <section className="settings-section">
          <h3 className="settings-section-title">外观</h3>
          <div className="settings-field">
            <span className="settings-label">主题颜色</span>
            <div className="color-control-row">
              <input
                className="color-input"
                type="color"
                value={accent}
                aria-label="自定义颜色"
                onChange={event => onAccentChange(event.target.value)}
              />
              <input
                className="input hex-input"
                type="text"
                ref={hexInputRef}
                value={hexText}
                maxLength={7}
                spellCheck={false}
                autoComplete="off"
                aria-label="颜色代码"
                onChange={(event) => {
                  const next = event.target.value
                  setHexText(next)
                  const normalized = normalizeAccent(next)
                  if (normalized) onAccentChange(normalized)
                }}
                onBlur={() => setHexText(accent.toUpperCase())}
              />
              <button
                type="button"
                className="button secondary compact"
                onClick={() => onAccentChange(DEFAULT_ACCENT)}
              >
                恢复默认
              </button>
            </div>
            <div className="accent-presets" role="group" aria-label="预设颜色">
              {PRESET_ACCENTS.map(preset => (
                <button
                  key={preset.value}
                  type="button"
                  className={`accent-swatch${accent === preset.value ? ' is-selected' : ''}`}
                  style={{ background: preset.value }}
                  title={preset.name}
                  aria-label={`主题颜色：${preset.name}`}
                  aria-pressed={accent === preset.value}
                  onClick={() => onAccentChange(preset.value)}
                />
              ))}
            </div>
          </div>
          <div className="settings-row">
            <span className="settings-label" id="corner-style-label">界面圆角</span>
            <div className="segmented" role="group" aria-labelledby="corner-style-label">
              {CORNER_OPTIONS.map(option => (
                <button
                  key={option.value}
                  type="button"
                  className={`segment${cornerStyle === option.value ? ' is-selected' : ''}`}
                  aria-pressed={cornerStyle === option.value}
                  onClick={() => onCornerStyleChange(option.value)}
                >
                  {option.label}
                </button>
              ))}
            </div>
          </div>
        </section>

        <div className="settings-divider" />

        <section className="settings-section">
          <h3 className="settings-section-title">行为</h3>
          <div className="settings-row">
            <span className="settings-label" id="auto-activate-label">保存后设为当前模型</span>
            <Switch
              checked={autoActivate}
              onChange={onAutoActivateChange}
              labelId="auto-activate-label"
            />
          </div>
        </section>

        <div className="settings-divider" />

        <section className="settings-section">
          <h3 className="settings-section-title">配置</h3>
          <div className="settings-field">
            <span className="settings-label">Codex 配置目录</span>
            <div className="settings-path-row">
              <code className="settings-path" title={codexHome}>{codexHome}</code>
              <button
                type="button"
                className="button secondary compact"
                onClick={onOpenConfigFolder}
              >
                打开目录
              </button>
            </div>
          </div>
        </section>
      </div>
    </dialog>,
    document.body,
  )
}
