import type { ReactNode } from 'react'
import type { ModelInfo } from './core/types.ts'
import { FileIcon, PlusIcon, RefreshIcon, SettingsIcon } from './ui/icons.tsx'

export function Sidebar({
  models,
  activeModel,
  selectedSlug,
  isNew,
  canOpenConfig,
  busy,
  onSelectModel,
  onNew,
  onOpenConfig,
  onOpenSettings,
  onRefresh,
}: {
  models: readonly ModelInfo[]
  activeModel: string
  selectedSlug: string | null
  isNew: boolean
  canOpenConfig: boolean
  busy: boolean
  onSelectModel: (slug: string) => void
  onNew: () => void
  onOpenConfig: () => void
  onOpenSettings: () => void
  onRefresh: () => void
}): ReactNode {
  return (
    <aside className="sidebar">
      <div className="sidebar-brand">
        <span className="sidebar-brand-name">Codex</span>
        <span className="brand-pill">模型</span>
      </div>
      <div className="sidebar-top">
        <button
          type="button"
          className={`new-model-button${isNew ? ' is-active' : ''}`}
          onClick={onNew}
          disabled={busy}
        >
          <PlusIcon size={18} />
          <span>新建模型</span>
        </button>
      </div>

      {models.length > 0 ? (
        <div className="model-navigation">
          <div className="sidebar-label">模型</div>
          <nav aria-label="模型列表">
            {models.map(model => {
              const isSelected = selectedSlug === model.slug
              const isActive = activeModel === model.slug
              return (
                <button
                  key={model.slug}
                  type="button"
                  className={`model-item${isSelected ? ' is-selected' : ''}`}
                  aria-current={isSelected ? 'true' : undefined}
                  disabled={busy}
                  title={model.displayName}
                  onClick={() => onSelectModel(model.slug)}
                >
                  <span className={`model-dot${isActive ? ' is-active' : ''}`} />
                  <span className="model-item-name">{model.displayName}</span>
                </button>
              )
            })}
          </nav>
        </div>
      ) : <div className="sidebar-spacer" />}

      <div className="sidebar-footer">
        {canOpenConfig ? (
          <button type="button" className="footer-button" onClick={onOpenConfig} disabled={busy}>
            <FileIcon size={17} />
            <span>配置文件</span>
          </button>
        ) : <span />}
        <div className="footer-actions">
          <button
            type="button"
            className="icon-button"
            title="设置"
            aria-label="设置"
            onClick={onOpenSettings}
          >
            <SettingsIcon size={17} />
          </button>
          <button
            type="button"
            className="icon-button"
            title="重新载入"
            aria-label="重新载入"
            onClick={onRefresh}
            disabled={busy}
          >
            <RefreshIcon size={17} />
          </button>
        </div>
      </div>
    </aside>
  )
}
