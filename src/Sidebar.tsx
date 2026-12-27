import type { ReactNode } from 'react'
import type { ModelInfo, ProviderInfo } from './core/types.ts'
import { FileIcon, PlusIcon, RefreshIcon, SettingsIcon } from './ui/icons.tsx'

interface ModelGroup {
  id: string
  label: string
  models: ModelInfo[]
}

export function groupModelsByProvider(
  models: readonly ModelInfo[],
  providers: readonly ProviderInfo[],
): ModelGroup[] {
  const groups: ModelGroup[] = []
  const placed = new Set<string>()
  const nameCounts = new Map<string, number>()
  for (const provider of providers) {
    nameCounts.set(provider.name, (nameCounts.get(provider.name) ?? 0) + 1)
  }
  for (const provider of providers) {
    placed.add(provider.id)
    const items = models.filter(model => model.providerId === provider.id)
    if (items.length === 0) continue
    const duplicated = (nameCounts.get(provider.name) ?? 0) > 1
    groups.push({
      id: provider.id,
      label: duplicated ? `${provider.name}（${provider.id}）` : provider.name,
      models: items,
    })
  }
  const unassigned = models.filter(model => !placed.has(model.providerId))
  if (unassigned.length > 0) {
    groups.push({ id: '__unassigned__', label: '未指定服务商', models: unassigned })
  }
  return groups
}

export function Sidebar({
  models,
  providers,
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
  providers: readonly ProviderInfo[]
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
  const groups = groupModelsByProvider(models, providers)
  const providersById = new Map(providers.map(provider => [provider.id, provider]))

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
            {groups.map(group => (
              <div className="model-group" key={group.id}>
                <div className="model-group-label" title={group.label}>
                  <span className="model-group-name">{group.label}</span>
                  <span className="model-group-count">{group.models.length}</span>
                </div>
                {group.models.map(model => {
                  const isSelected = selectedSlug === model.slug
                  const isActive = activeModel === model.slug
                  const provider = providersById.get(model.providerId)
                  return (
                    <button
                      key={model.slug}
                      type="button"
                      className={`model-item${isSelected ? ' is-selected' : ''}`}
                      aria-current={isSelected ? 'true' : undefined}
                      disabled={busy}
                      title={provider ? `${model.displayName} · ${provider.name}` : model.displayName}
                      onClick={() => onSelectModel(model.slug)}
                    >
                      <span className={`model-dot${isActive ? ' is-active' : ''}`} />
                      <span className="model-item-name">{model.displayName}</span>
                    </button>
                  )
                })}
              </div>
            ))}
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