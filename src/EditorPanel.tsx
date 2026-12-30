import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import type { ManagerState } from './core/types.ts'
import {
  effortChoicesForDraft,
  formatTokenCount,
  NEW_PROVIDER,
  parseTokenCount,
  sameDraft,
  seedReasoning,
  selectedProviderInfo,
  draftTitle,
  type EditorDraft,
  type EditorErrors,
  type ProviderDraft,
} from './editor.ts'
import { sortEfforts } from './core/efforts.ts'
import { Select, Switch, type SelectOption } from './ui/controls.tsx'
import {
  EyeIcon,
  EyeOffIcon,
  TrashIcon,
  UndoIcon,
  XIcon,
} from './ui/icons.tsx'

function errorId(field: string): string {
  return `error-${field}`
}

function describedBy(field: string, errors: EditorErrors, has: boolean): string | undefined {
  return has && errors[field as keyof EditorErrors] ? errorId(field) : undefined
}

function ProviderDraftEditor({
  state,
  draft,
  errors,
  disabled,
  onChange,
}: {
  state: ManagerState
  draft: EditorDraft
  errors: EditorErrors
  disabled: boolean
  onChange: (next: EditorDraft) => void
}): ReactNode {
  const [revealKey, setRevealKey] = useState(false)
  const provider = selectedProviderInfo(state, draft)
  const isBuiltin = provider?.builtin === true
  const providerDraft = draft.provider
  const isNewProvider = providerDraft.providerId === NEW_PROVIDER
  const customProviders = state.providers.filter(candidate => !candidate.builtin && !candidate.gateway)
  const nameCounts = new Map<string, number>()
  for (const candidate of customProviders) {
    nameCounts.set(candidate.name, (nameCounts.get(candidate.name) ?? 0) + 1)
  }
  const providerOptions: SelectOption[] = customProviders.map(candidate => ({
    value: candidate.id,
    label: (nameCounts.get(candidate.name) ?? 0) > 1 ? `${candidate.name}（${candidate.id}）` : candidate.name,
  }))
  if (provider?.builtin) {
    providerOptions.push({ value: provider.id, label: `${provider.name}（内置）` })
  }
  providerOptions.push({ value: NEW_PROVIDER, label: '新建服务商' })

  useEffect(() => {
    setRevealKey(false)
  }, [draft.originalSlug, providerDraft.providerId, providerDraft.authMode])

  const updateProvider = (patch: Partial<ProviderDraft>): void => {
    onChange({ ...draft, provider: { ...draft.provider, ...patch } })
  }

  const chooseProvider = (providerId: string): void => {
    if (providerId === NEW_PROVIDER) {
      onChange({
        ...draft,
        provider: {
          providerId: NEW_PROVIDER,
          name: '',
          baseUrl: '',
          authMode: 'apiKey',
          envKey: '',
          apiKey: '',
          clearToken: false,
        },
      })
      return
    }
    const chosen = state.providers.find(candidate => candidate.id === providerId)
    if (!chosen) return
    onChange({
      ...draft,
      provider: {
        providerId: chosen.id,
        name: chosen.name,
        baseUrl: chosen.baseUrl,
        authMode: chosen.authMode === 'env' ? 'env' : 'apiKey',
        envKey: chosen.envKey ?? '',
        apiKey: '',
        clearToken: false,
      },
    })
  }

  const canClearSavedToken = !isNewProvider
    && provider?.builtin === false
    && provider.hasToken
    && providerDraft.authMode === 'apiKey'
    && providerDraft.apiKey === ''
  const showReveal = providerDraft.authMode === 'apiKey' && providerDraft.apiKey.length > 0
  const showClear = canClearSavedToken && !providerDraft.clearToken
  const showUndoClear = canClearSavedToken && providerDraft.clearToken
  const hasKeyActions = showReveal || showClear || showUndoClear
  const keyPlaceholder = providerDraft.authMode === 'env'
    ? '例如 EXAMPLE_API_KEY'
    : showClear
      ? (provider?.tokenMasked ?? '••••••••')
      : 'API Key'

  return (
    <>
      <div className="field-row">
        <label className="field-label" htmlFor="provider-select">服务商</label>
        <div className="field-control">
          <Select
            id="provider-select"
            value={providerDraft.providerId}
            options={providerOptions}
            onChange={chooseProvider}
            disabled={disabled}
          />
        </div>
      </div>

      {isBuiltin ? (
        <div className="field-row">
          <span className="field-label">认证</span>
          <div className="field-control">
            <span className="inline-note">内置服务商</span>
          </div>
        </div>
      ) : (
        <>
          <div className="field-row">
            <label className="field-label" htmlFor="provider-name">服务商名称</label>
            <div className="field-control">
              <input
                id="provider-name"
                className="input"
                type="text"
                value={providerDraft.name}
                placeholder="例如 Example"
                autoComplete="off"
                spellCheck={false}
                disabled={disabled}
                onChange={event => updateProvider({ name: event.target.value })}
              />
            </div>
          </div>

          <div className="field-row">
            <label className="field-label" htmlFor="provider-base-url">Base URL</label>
            <div className="field-control">
              <input
                id="provider-base-url"
                className="input"
                type="url"
                value={providerDraft.baseUrl}
                placeholder="https://api.example.com/v1"
                autoComplete="off"
                autoCapitalize="none"
                spellCheck={false}
                disabled={disabled}
                aria-invalid={Boolean(errors.baseUrl) || undefined}
                aria-describedby={describedBy('baseUrl', errors, true)}
                onChange={event => updateProvider({ baseUrl: event.target.value })}
              />
              {errors.baseUrl ? <p className="field-error" id={errorId('baseUrl')}>{errors.baseUrl}</p> : null}
            </div>
          </div>

          <div className="field-row">
            <span className="field-label">认证</span>
            <div className="field-control">
              <div className="segmented" role="group" aria-label="认证方式">
                <button
                  type="button"
                  className={`segment${providerDraft.authMode === 'apiKey' ? ' is-selected' : ''}`}
                  aria-pressed={providerDraft.authMode === 'apiKey'}
                  disabled={disabled}
                  onClick={() => updateProvider({ authMode: 'apiKey' })}
                >
                  API Key
                </button>
                <button
                  type="button"
                  className={`segment${providerDraft.authMode === 'env' ? ' is-selected' : ''}`}
                  aria-pressed={providerDraft.authMode === 'env'}
                  disabled={disabled}
                  onClick={() => updateProvider({ authMode: 'env' })}
                >
                  环境变量
                </button>
              </div>
            </div>
          </div>

          {providerDraft.authMode === 'env' ? (
            <div className="field-row">
              <label className="field-label" htmlFor="provider-env-key">环境变量</label>
              <div className="field-control">
                <input
                  id="provider-env-key"
                  className="input"
                  type="text"
                  value={providerDraft.envKey}
                  placeholder="例如 EXAMPLE_API_KEY"
                  autoComplete="off"
                  autoCapitalize="characters"
                  spellCheck={false}
                  disabled={disabled}
                  aria-invalid={Boolean(errors.envKey) || undefined}
                  aria-describedby={describedBy('envKey', errors, true)}
                  onChange={event => updateProvider({ envKey: event.target.value })}
                />
                {errors.envKey ? <p className="field-error" id={errorId('envKey')}>{errors.envKey}</p> : null}
              </div>
            </div>
          ) : (
            <div className="field-row">
              <label className="field-label" htmlFor="provider-api-key">API Key</label>
              <div className="field-control">
                <div className={`input-with-actions${hasKeyActions ? ' has-actions' : ''}`}>
                  <input
                    id="provider-api-key"
                    className="input"
                    type={revealKey ? 'text' : 'password'}
                    value={providerDraft.apiKey}
                    placeholder={keyPlaceholder}
                    autoComplete="new-password"
                    autoCapitalize="none"
                    spellCheck={false}
                    disabled={disabled}
                    aria-invalid={Boolean(errors.apiKey) || undefined}
                    aria-describedby={describedBy('apiKey', errors, true)}
                    onChange={event => updateProvider({ apiKey: event.target.value })}
                  />
                  {hasKeyActions ? (
                    <span className="input-actions">
                      {showReveal ? (
                        <button
                          type="button"
                          className="input-icon-button"
                          aria-label={revealKey ? '隐藏 API Key' : '显示 API Key'}
                          title={revealKey ? '隐藏 API Key' : '显示 API Key'}
                          disabled={disabled}
                          onClick={() => setRevealKey(value => !value)}
                        >
                          {revealKey ? <EyeOffIcon size={17} /> : <EyeIcon size={17} />}
                        </button>
                      ) : null}
                      {showClear ? (
                        <button
                          type="button"
                          className="input-icon-button"
                          aria-label="清除已保存的 API Key"
                          title="清除已保存的 API Key"
                          disabled={disabled}
                          onClick={() => updateProvider({ apiKey: '', clearToken: true })}
                        >
                          <XIcon size={16} />
                        </button>
                      ) : null}
                      {showUndoClear ? (
                        <button
                          type="button"
                          className="input-icon-button"
                          aria-label="撤销清除"
                          title="撤销清除"
                          disabled={disabled}
                          onClick={() => updateProvider({ clearToken: false })}
                        >
                          <UndoIcon size={16} />
                        </button>
                      ) : null}
                    </span>
                  ) : null}
                </div>
                {errors.apiKey ? <p className="field-error" id={errorId('apiKey')}>{errors.apiKey}</p> : null}
              </div>
            </div>
          )}
        </>
      )}
    </>
  )
}

export function EditorPanel({
  state,
  draft,
  baseDraft,
  errors,
  busy,
  onDraftChange,
  onSave,
  onSetCurrent,
  onDelete,
}: {
  state: ManagerState
  draft: EditorDraft
  baseDraft: EditorDraft
  errors: EditorErrors
  busy: boolean
  onDraftChange: (next: EditorDraft) => void
  onSave: () => void
  onSetCurrent: () => void
  onDelete: () => void
}): ReactNode {
  const isNew = draft.originalSlug === null
  const isActive = !isNew && state.activeModel === draft.originalSlug
  const dirty = !sameDraft(draft, baseDraft)
  const choices = effortChoicesForDraft(state, draft)

  const updateDraft = (patch: Partial<EditorDraft>): void => {
    onDraftChange({ ...draft, ...patch })
  }

  const toggleReasoning = (checked: boolean): void => {
    if (!checked) {
      updateDraft({ reasoning: false })
      return
    }
    if (draft.efforts.length === 0 || !draft.efforts.includes(draft.defaultEffort)) {
      const seed = seedReasoning(choices)
      updateDraft({ reasoning: true, efforts: seed.efforts, defaultEffort: seed.defaultEffort })
    } else {
      updateDraft({ reasoning: true })
    }
  }

  const toggleEffort = (effort: string): void => {
    if (draft.efforts.includes(effort)) {
      if (draft.efforts.length <= 1) return
      const remaining = sortEfforts(draft.efforts.filter(candidate => candidate !== effort))
      updateDraft({
        efforts: remaining,
        defaultEffort: draft.defaultEffort === effort ? (remaining[0] as string) : draft.defaultEffort,
      })
      return
    }
    const nextEfforts = sortEfforts([...draft.efforts, effort])
    updateDraft({
      efforts: nextEfforts,
      defaultEffort: draft.efforts.includes(draft.defaultEffort) ? draft.defaultEffort : effort,
    })
  }

  const submitForm = (event: FormEvent<HTMLFormElement>): void => {
    event.preventDefault()
    onSave()
  }

  const saveLabel = isNew ? '添加模型' : '保存'

  return (
    <form className="editor" noValidate onSubmit={submitForm}>
      <div className="editor-header">
        <div className="editor-heading">
          <h1 className="editor-title">{draftTitle(draft, isNew)}</h1>
          {isActive ? (
            <span className="active-badge">
              当前模型
            </span>
          ) : null}
        </div>
        <div className="editor-actions">
          {!isNew && state.models.length > 1 ? (
            <button
              type="button"
              className="icon-button danger-hover"
              title="删除模型"
              aria-label="删除模型"
              disabled={busy}
              onClick={onDelete}
            >
              <TrashIcon size={18} />
            </button>
          ) : null}
          {!isNew && !isActive ? (
            <button
              type="button"
              className="button secondary"
              disabled={busy}
              onClick={onSetCurrent}
            >
              设为当前
            </button>
          ) : null}
          <button
            type="submit"
            className="button primary"
            disabled={busy || !dirty}
            aria-busy={busy || undefined}
          >
            {saveLabel}
          </button>
        </div>
      </div>

      <div className="editor-sheet" key={draft.originalSlug ?? '__new__'}>
        <section className="sheet-section" aria-labelledby="section-model">
          <h2 className="section-title" id="section-model">模型</h2>
          <p className="section-hint">模型名、上下文大小、推理强度与图片输入请以服务商提供的信息为准。</p>

          <div className="field-row">
            <label className="field-label" htmlFor="model-slug">模型名</label>
            <div className="field-control">
              <input
                id="model-slug"
                className="input"
                type="text"
                value={draft.slug}
                placeholder="例如 example-model"
                autoComplete="off"
                autoCapitalize="none"
                spellCheck={false}
                disabled={busy}
                aria-invalid={Boolean(errors.slug) || undefined}
                aria-describedby={describedBy('slug', errors, true)}
                onChange={event => updateDraft({ slug: event.target.value })}
              />
              {errors.slug ? <p className="field-error" id={errorId('slug')}>{errors.slug}</p> : null}
            </div>
          </div>

          <div className="field-row">
            <label className="field-label" htmlFor="model-display-name">显示名</label>
            <div className="field-control">
              <input
                id="model-display-name"
                className="input"
                type="text"
                value={draft.displayName}
                placeholder="例如 Example Model"
                autoComplete="off"
                spellCheck={false}
                disabled={busy}
                onChange={event => updateDraft({ displayName: event.target.value })}
              />
            </div>
          </div>

          <div className="field-row">
            <span className="field-label" id="reasoning-label">推理</span>
            <div className="field-control">
              <Switch
                checked={draft.reasoning}
                onChange={toggleReasoning}
                labelId="reasoning-label"
                disabled={busy}
              />
            </div>
          </div>

          {draft.reasoning ? (
            <>
              <div className="field-row">
                <span className="field-label" id="efforts-label">推理强度</span>
                <div className="field-control">
                  <div className="chips" role="group" aria-labelledby="efforts-label">
                    {choices.map(effort => {
                      const selected = draft.efforts.includes(effort)
                      const isLastSelected = selected && draft.efforts.length <= 1
                      return (
                        <button
                          key={effort}
                          type="button"
                          className={`effort-chip${selected ? ' is-selected' : ''}`}
                          aria-pressed={selected}
                          disabled={busy || isLastSelected}
                          onClick={() => toggleEffort(effort)}
                        >
                          {effort}
                        </button>
                      )
                    })}
                  </div>
                  {errors.efforts ? <p className="field-error" id={errorId('efforts')}>{errors.efforts}</p> : null}
                </div>
              </div>

              <div className="field-row">
                <label className="field-label" htmlFor="default-effort">默认强度</label>
                <div className="field-control">
                  <Select
                    id="default-effort"
                    value={draft.efforts.includes(draft.defaultEffort) ? draft.defaultEffort : (draft.efforts[0] ?? '')}
                    options={draft.efforts.map(effort => ({ value: effort, label: effort }))}
                    onChange={defaultEffort => updateDraft({ defaultEffort })}
                    disabled={busy}
                  />
                  {errors.defaultEffort ? <p className="field-error" id={errorId('defaultEffort')}>{errors.defaultEffort}</p> : null}
                </div>
              </div>
            </>
          ) : null}

          <div className="field-row">
            <label className="field-label" htmlFor="model-context">上下文大小</label>
            <div className="field-control">
              <div className="suffix-input">
                <input
                  id="model-context"
                  className="input"
                  type="text"
                  inputMode="numeric"
                  value={draft.contextRaw}
                  placeholder="例如 128000"
                  autoComplete="off"
                  spellCheck={false}
                  disabled={busy}
                  aria-invalid={Boolean(errors.context) || undefined}
                  aria-describedby={describedBy('context', errors, true)}
                  onChange={event => updateDraft({ contextRaw: event.target.value })}
                  onBlur={() => {
                    const parsed = parseTokenCount(draft.contextRaw)
                    if (parsed !== null) {
                      const formatted = formatTokenCount(parsed)
                      if (formatted !== draft.contextRaw) updateDraft({ contextRaw: formatted })
                    }
                  }}
                />
                <span className="input-suffix">tokens</span>
              </div>
              {errors.context ? <p className="field-error" id={errorId('context')}>{errors.context}</p> : null}
            </div>
          </div>

          <div className="field-row">
            <span className="field-label" id="image-input-label">图片输入</span>
            <div className="field-control">
              <Switch
                checked={draft.imageInput}
                onChange={imageInput => updateDraft({ imageInput })}
                labelId="image-input-label"
                disabled={busy}
              />
            </div>
          </div>
        </section>

        <div className="sheet-divider" />

        <section className="sheet-section" aria-labelledby="section-provider">
          <h2 className="section-title" id="section-provider">服务商</h2>
          <p className="section-hint">Base URL、认证信息与模型列表请以服务商提供的信息为准。</p>
          <ProviderDraftEditor
            state={state}
            draft={draft}
            errors={errors}
            disabled={busy}
            onChange={onDraftChange}
          />
        </section>
      </div>
    </form>
  )
}
