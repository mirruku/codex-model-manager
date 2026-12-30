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
import type { GatewayInput, GatewayState } from '../core/types.ts'
import { Switch } from './controls.tsx'
import { XIcon } from './icons.tsx'
import { findSettingsPath, SettingsTree, type SettingsTreeNode } from './SettingsTree.tsx'
import {
  PROJECT_URL,
  THIRD_PARTY_COMPONENTS,
  THIRD_PARTY_LICENSES,
  type ThirdPartyComponent,
} from '../thirdPartyNotices.ts'

const SETTINGS_TREE: SettingsTreeNode[] = [
  {
    id: 'appearance',
    label: '外观',
    children: [
      { id: 'appearance.theme', label: '主题颜色' },
      { id: 'appearance.corners', label: '界面圆角' },
    ],
  },
  {
    id: 'behavior',
    label: '行为',
    children: [
      { id: 'behavior.activation', label: '模型保存' },
    ],
  },
  {
    id: 'gateway',
    label: '统一网关',
    children: [
      { id: 'gateway.basic', label: '基本设置' },
      { id: 'gateway.advanced', label: '高级设置' },
    ],
  },
  {
    id: 'config',
    label: '配置',
    children: [
      { id: 'config.directory', label: '配置目录' },
    ],
  },
  {
    id: 'about',
    label: '关于',
    children: [
      { id: 'about.licenses', label: '开源许可' },
    ],
  },
]

export function SettingsDialog({
  accent,
  cornerStyle,
  autoActivate,
  codexHome,
  gateway,
  gatewayBusy,
  onAccentChange,
  onCornerStyleChange,
  onAutoActivateChange,
  onGatewayChange,
  onOpenConfigFolder,
  onClose,
}: {
  accent: string
  cornerStyle: CornerStyle
  autoActivate: boolean
  codexHome: string
  gateway: GatewayState
  gatewayBusy: boolean
  onAccentChange: (accent: string) => void
  onCornerStyleChange: (style: CornerStyle) => void
  onAutoActivateChange: (value: boolean) => void
  onGatewayChange: (input: GatewayInput) => void
  onOpenConfigFolder: () => void
  onClose: () => void
}): ReactNode {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const hexInputRef = useRef<HTMLInputElement>(null)
  const titleId = useId()
  const [selectedId, setSelectedId] = useState('appearance.theme')
  const [hexText, setHexText] = useState(accent.toUpperCase())
  const [portText, setPortText] = useState(String(gateway.port))
  const [timeoutText, setTimeoutText] = useState(String(gateway.timeoutSeconds))
  const [copied, setCopied] = useState(false)

  useEffect(() => {
    setPortText(String(gateway.port))
  }, [gateway.port])

  useEffect(() => {
    setTimeoutText(String(gateway.timeoutSeconds))
  }, [gateway.timeoutSeconds])

  const applyPort = (text: string): void => {
    const value = Number(text.trim())
    if (!Number.isInteger(value) || value < 1024 || value > 65535) {
      setPortText(String(gateway.port))
      return
    }
    if (value === gateway.port) return
    onGatewayChange({ enabled: gateway.enabled, port: value, autoStart: gateway.autoStart, timeoutSeconds: gateway.timeoutSeconds })
  }

  const applyTimeout = (text: string): void => {
    const value = Number(text.trim())
    if (!Number.isInteger(value) || value < 10 || value > 600) {
      setTimeoutText(String(gateway.timeoutSeconds))
      return
    }
    if (value === gateway.timeoutSeconds) return
    onGatewayChange({ enabled: gateway.enabled, port: gateway.port, autoStart: gateway.autoStart, timeoutSeconds: value })
  }

  const copyBaseUrl = (): void => {
    void navigator.clipboard?.writeText(gateway.baseUrl).then(() => {
      setCopied(true)
      window.setTimeout(() => setCopied(false), 1600)
    })
  }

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

  const path = findSettingsPath(SETTINGS_TREE, selectedId) ?? []
  const current = path[path.length - 1]
  const breadcrumb = path.slice(0, -1).map(node => node.label).join(' / ')

  const renderPage = (): ReactNode => {
    switch (selectedId) {
      case 'appearance.theme':
        return (
          <div className="settings-section">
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
            <p className="settings-hint">
              按钮文字与强调文字的颜色会根据所选颜色自动调整对比度。
            </p>
          </div>
        )
      case 'appearance.corners':
        return (
          <div className="settings-section">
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
            <p className="settings-hint">
              输入框、按钮、卡片与弹窗使用统一的圆角档位。
            </p>
          </div>
        )
      case 'behavior.activation':
        return (
          <div className="settings-section">
            <div className="settings-row">
              <span className="settings-label" id="auto-activate-label">保存后设为当前模型</span>
              <Switch
                checked={autoActivate}
                onChange={onAutoActivateChange}
                labelId="auto-activate-label"
              />
            </div>
            <p className="settings-hint">
              开启后，保存任意模型都会同时将其设为当前模型；默认关闭。
            </p>
          </div>
        )
      case 'gateway.basic':
        return (
          <div className="settings-section">
            <div className="settings-row">
              <span className="settings-label" id="gateway-enabled-label">启用本地网关</span>
              <Switch
                checked={gateway.enabled}
                disabled={gatewayBusy}
                onChange={checked => onGatewayChange({ enabled: checked, port: gateway.port, autoStart: gateway.autoStart, timeoutSeconds: gateway.timeoutSeconds })}
                labelId="gateway-enabled-label"
              />
            </div>
            <p className="settings-hint">
              Codex 只保留一个服务商指向本地网关，请求按模型名转发到对应厂商；在 Codex 里换模型就等于换厂商，同一对话可以继续。
            </p>
            <div className="settings-field">
              <span className="settings-label">监听端口</span>
              <div className="settings-inline">
                <input
                  className="input port-input"
                  type="text"
                  inputMode="numeric"
                  value={portText}
                  disabled={gatewayBusy}
                  spellCheck={false}
                  autoComplete="off"
                  aria-label="网关端口"
                  onChange={event => setPortText(event.target.value)}
                  onBlur={() => applyPort(portText)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') applyPort(portText)
                  }}
                />
                <span className={`settings-status${gateway.error ? ' is-error' : ''}`}>
                  {gateway.error
                    ? gateway.error
                    : gateway.running
                      ? `运行中 · ${gateway.baseUrl}`
                      : gateway.enabled
                        ? '已启用，尚未运行'
                        : '未启用'}
                </span>
              </div>
            </div>
            {gateway.running ? (
              <div className="settings-inline">
                <code className="settings-path" title={gateway.baseUrl}>{gateway.baseUrl}</code>
                <button type="button" className="button secondary compact" onClick={copyBaseUrl}>
                  {copied ? '已复制' : '复制地址'}
                </button>
              </div>
            ) : null}
            <div className="settings-row">
              <span className="settings-label" id="gateway-autostart-label">开机自启</span>
              <Switch
                checked={gateway.autoStart}
                disabled={gatewayBusy}
                onChange={checked => onGatewayChange({ enabled: gateway.enabled, port: gateway.port, autoStart: checked, timeoutSeconds: gateway.timeoutSeconds })}
                labelId="gateway-autostart-label"
              />
            </div>
            <p className="settings-hint">
              开启后，登录 Windows 时自动在后台启动统一网关，无需手动打开本应用。
            </p>
          </div>
        )
      case 'gateway.advanced':
        return (
          <div className="settings-section">
            <div className="settings-field">
              <span className="settings-label">上游无响应超时</span>
              <div className="settings-inline">
                <input
                  className="input port-input"
                  type="text"
                  inputMode="numeric"
                  value={timeoutText}
                  disabled={gatewayBusy}
                  spellCheck={false}
                  autoComplete="off"
                  aria-label="上游无响应超时（秒）"
                  onChange={event => setTimeoutText(event.target.value)}
                  onBlur={() => applyTimeout(timeoutText)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') applyTimeout(timeoutText)
                  }}
                />
                <span className="settings-status">秒（10–600，默认 180）</span>
              </div>
              <p className="settings-hint">
                上游超过该时间没有返回任何数据时，中断本次请求；调大可避免深度思考期间因长时间无输出而断流。设置保存在 .codex-model-manager.json 的 gateway.timeoutSeconds。
              </p>
            </div>
          </div>
        )
      case 'about.licenses': {
        const runtime = THIRD_PARTY_COMPONENTS.filter(component => component.runtime)
        const tools = THIRD_PARTY_COMPONENTS.filter(component => !component.runtime)
        const renderComponents = (items: readonly ThirdPartyComponent[]): ReactNode => (
          <ul className="notice-list">
            {items.map(component => (
              <li className="notice-item" key={component.name}>
                <div className="notice-item-head">
                  <span className="notice-item-name">{component.name}</span>
                  <span className="notice-item-version">{component.version}</span>
                </div>
                <p className="notice-item-copyright">{component.copyright}</p>
                <p className="notice-item-usage">{component.usage}</p>
                <p className="notice-item-license-text">许可证：{component.license}</p>
              </li>
            ))}
          </ul>
        )
        return (
          <div className="settings-section notice-page">
            <div className="notice-project">
              <span className="notice-project-label">项目地址</span>
              <code className="notice-project-url">{PROJECT_URL}</code>
            </div>
            <p className="settings-hint notice-intro">
              本应用在以下开源项目的基础上构建，感谢各项目作者与贡献者。
            </p>
            <h4 className="notice-group-title">随应用分发</h4>
            {renderComponents(runtime)}
            <h4 className="notice-group-title">开发与构建工具</h4>
            {renderComponents(tools)}
            <p className="settings-hint">
              构建工具链的传递依赖及许可证见 package-lock.json 与各包的 LICENSE 文件。
            </p>
            <h4 className="notice-group-title">许可证全文</h4>
            <div className="notice-licenses">
              {THIRD_PARTY_LICENSES.map(license => (
                <details className="notice-license" key={license.id}>
                  <summary>{license.title}</summary>
                  <pre className="notice-license-text">{license.text}</pre>
                </details>
              ))}
            </div>
          </div>
        )
      }
      case 'config.directory':
        return (
          <div className="settings-section">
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
              <p className="settings-hint">
                界面偏好保存在本机，重启后继续生效，不会写入 Codex 配置文件。
              </p>
            </div>
          </div>
        )
      default:
        return null
    }
  }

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

        <div className="settings-body">
          <aside className="settings-sidebar">
            <SettingsTree
              nodes={SETTINGS_TREE}
              selectedId={selectedId}
              onSelect={setSelectedId}
            />
          </aside>
          <section className="settings-pane">
            <header className="settings-page-header">
              {breadcrumb ? <span className="settings-page-kicker">{breadcrumb}</span> : null}
              <h3 className="settings-page-title">{current?.label ?? ''}</h3>
            </header>
            <div className="settings-page-body">{renderPage()}</div>
          </section>
        </div>
      </div>
    </dialog>,
    document.body,
  )
}