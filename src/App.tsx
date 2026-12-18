import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { bridge } from './api.ts'
import type { ManagerState, ModelInfo } from './core/types.ts'
import {
  buildSaveInput,
  defaultSelectionSlug,
  draftFromModel,
  newDraft,
  sameDraft,
  validateDraft,
  type EditorDraft,
  type EditorErrors,
  type EditorField,
} from './editor.ts'
import { EditorPanel } from './EditorPanel.tsx'
import { Sidebar } from './Sidebar.tsx'
import { ConfirmDialog } from './ui/ConfirmDialog.tsx'
import { SettingsDialog } from './ui/SettingsDialog.tsx'
import {
  applyCornerStyle,
  loadAutoActivate,
  loadCornerStyle,
  saveAutoActivate,
  saveCornerStyle,
  type CornerStyle,
} from './preferences.ts'
import {
  applyAccent,
  loadAccent,
  normalizeAccent,
  saveAccent,
} from './theme.ts'

type Selection = { kind: 'model'; slug: string } | { kind: 'new' } | null
type Toast = { message: string; tone: 'neutral' | 'error' }

const FIELD_IDS: Record<EditorField, string> = {
  slug: 'model-slug',
  context: 'model-context',
  efforts: 'efforts-label',
  defaultEffort: 'default-effort',
  baseUrl: 'provider-base-url',
  envKey: 'provider-env-key',
  apiKey: 'provider-api-key',
}
const FIELD_ORDER: EditorField[] = ['slug', 'context', 'efforts', 'defaultEffort', 'baseUrl', 'envKey', 'apiKey']

function resolveSelection(state: ManagerState, preferred?: Selection): Selection {
  if (preferred?.kind === 'new') return { kind: 'new' }
  if (preferred?.kind === 'model' && state.models.some(model => model.slug === preferred.slug)) {
    return preferred
  }
  const slug = defaultSelectionSlug(state)
  return slug ? { kind: 'model', slug } : null
}

function draftForSelection(state: ManagerState, selection: Selection): EditorDraft | null {
  if (!selection) return null
  if (selection.kind === 'new') return newDraft(state)
  const model = state.models.find(candidate => candidate.slug === selection.slug)
  return model ? draftFromModel(state, model) : null
}

function focusFirstError(errors: EditorErrors): void {
  for (const field of FIELD_ORDER) {
    if (!errors[field]) continue
    if (field === 'efforts') {
      document.querySelector<HTMLButtonElement>('.effort-chip:not(:disabled)')?.focus()
      return
    }
    const element = document.getElementById(FIELD_IDS[field])
    if (element) {
      element.focus()
      return
    }
  }
}

export default function App(): ReactNode {
  const [state, setState] = useState<ManagerState | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [selection, setSelection] = useState<Selection>(null)
  const [draft, setDraft] = useState<EditorDraft | null>(null)
  const [baseDraft, setBaseDraft] = useState<EditorDraft | null>(null)
  const [errors, setErrors] = useState<EditorErrors>({})
  const [busy, setBusy] = useState(false)
  const [toast, setToast] = useState<Toast | null>(null)
  const [leaveConfirm, setLeaveConfirm] = useState<{ run: () => void } | null>(null)
  const [deleteSlug, setDeleteSlug] = useState<string | null>(null)
  const [settingsOpen, setSettingsOpen] = useState(() => new URLSearchParams(window.location.search).has('settings'))
  const [accent, setAccent] = useState<string>(() => loadAccent())
  const [cornerStyle, setCornerStyle] = useState<CornerStyle>(() => loadCornerStyle())
  const [autoActivate, setAutoActivate] = useState<boolean>(() => loadAutoActivate())

  const isDirty = draft !== null && baseDraft !== null && !sameDraft(draft, baseDraft)

  const commitState = useCallback((nextState: ManagerState, preferred?: Selection) => {
    const nextSelection = resolveSelection(nextState, preferred)
    const nextDraft = draftForSelection(nextState, nextSelection)
    setState(nextState)
    setSelection(nextSelection)
    setDraft(nextDraft)
    setBaseDraft(nextDraft)
    setErrors({})
    setLoadError(null)
  }, [])

  const loadInitial = useCallback(async () => {
    const result = await bridge.getState()
    if (result.ok) commitState(result.value)
    else setLoadError(result.error)
  }, [commitState])

  useEffect(() => {
    void loadInitial()
  }, [loadInitial])

  useEffect(() => {
    if (!toast) return
    const timer = window.setTimeout(() => setToast(null), toast.tone === 'error' ? 5200 : 2600)
    return () => window.clearTimeout(timer)
  }, [toast])

  useEffect(() => {
    if (!isDirty || bridge.isDesktop) return
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [isDirty])

  const applyLocalSelection = (nextSelection: Selection): void => {
    if (!state) return
    const resolved = resolveSelection(state, nextSelection)
    const nextDraft = draftForSelection(state, resolved)
    setSelection(resolved)
    setDraft(nextDraft)
    setBaseDraft(nextDraft)
    setErrors({})
  }

  const requestSelection = (nextSelection: Selection): void => {
    if (!state || !nextSelection) return
    const currentKey = selection?.kind === 'new' ? 'new' : selection?.slug ?? ''
    const nextKey = nextSelection.kind === 'new' ? 'new' : nextSelection.slug
    if (currentKey === nextKey) return
    if (isDirty) {
      setLeaveConfirm({
        run: () => {
          setLeaveConfirm(null)
          applyLocalSelection(nextSelection)
        },
      })
    } else {
      applyLocalSelection(nextSelection)
    }
  }

  const handleDraftChange = (next: EditorDraft): void => {
    setDraft(next)
    if (Object.keys(errors).length > 0) setErrors({})
  }

  const runSave = async (activate: boolean): Promise<void> => {
    if (!draft || !state || busy) return
    const found = validateDraft(draft, state)
    if (Object.keys(found).length > 0) {
      setErrors(found)
      focusFirstError(found)
      return
    }
    const wasNew = draft.originalSlug === null
    const savedSlug = draft.slug.trim()
    setBusy(true)
    const result = await bridge.saveModel(buildSaveInput(draft, activate || autoActivate))
    setBusy(false)
    if (!result.ok) {
      setToast({ message: result.error, tone: 'error' })
      return
    }
    commitState(result.value, { kind: 'model', slug: savedSlug })
    setToast({
      message: activate ? '已设为当前' : wasNew ? '已添加' : '已保存',
      tone: 'neutral',
    })
  }

  const reloadFromDisk = async (): Promise<void> => {
    if (busy) return
    setBusy(true)
    const result = await bridge.getState()
    setBusy(false)
    if (!result.ok) {
      setToast({ message: result.error, tone: 'error' })
      return
    }
    const preferred = selection?.kind === 'model' ? selection : undefined
    commitState(result.value, preferred)
    setToast({ message: '已重新载入', tone: 'neutral' })
  }

  const requestReload = (): void => {
    if (isDirty) {
      setLeaveConfirm({
        run: () => {
          setLeaveConfirm(null)
          void reloadFromDisk()
        },
      })
    } else {
      void reloadFromDisk()
    }
  }

  const confirmDelete = async (): Promise<void> => {
    if (!deleteSlug || busy) return
    setBusy(true)
    const result = await bridge.deleteModel(deleteSlug)
    setBusy(false)
    setDeleteSlug(null)
    if (!result.ok) {
      setToast({ message: result.error, tone: 'error' })
      return
    }
    const preferred: Selection = result.value.models.some(model => model.slug === result.value.activeModel)
      ? { kind: 'model', slug: result.value.activeModel }
      : result.value.models[0]
        ? { kind: 'model', slug: result.value.models[0].slug }
        : null
    commitState(result.value, preferred)
    setToast({ message: '已删除', tone: 'neutral' })
  }

  const openConfig = async (): Promise<void> => {
    const result = await bridge.openConfig()
    if (!result.ok) setToast({ message: result.error, tone: 'error' })
  }

  const openConfigFolder = async (): Promise<void> => {
    const result = await bridge.openConfigFolder()
    if (!result.ok) setToast({ message: result.error, tone: 'error' })
  }

  const changeAccent = (value: string): void => {
    const normalized = normalizeAccent(value)
    if (!normalized) return
    applyAccent(normalized)
    saveAccent(normalized)
    setAccent(normalized)
  }

  const changeCornerStyle = (value: CornerStyle): void => {
    applyCornerStyle(value)
    saveCornerStyle(value)
    setCornerStyle(value)
  }

  const changeAutoActivate = (value: boolean): void => {
    saveAutoActivate(value)
    setAutoActivate(value)
  }

  const deleteTarget: ModelInfo | undefined = deleteSlug
    ? state?.models.find(model => model.slug === deleteSlug)
    : undefined

  let content: ReactNode
  if (!state) {
    content = loadError ? (
      <div className="center-state error-state">
        <h1>无法读取配置</h1>
        <p>{loadError}</p>
        <button
          type="button"
          className="button primary"
          onClick={() => {
            setLoadError(null)
            void loadInitial()
          }}
        >
          重试
        </button>
      </div>
    ) : (
      <div className="center-state">
        <span className="spinner large" role="status" aria-label="正在读取配置" />
      </div>
    )
  } else if (!draft) {
    content = (
      <div className="center-state empty-state">
        <h1>还没有模型</h1>
        <button type="button" className="button primary" onClick={() => requestSelection({ kind: 'new' })}>
          新建模型
        </button>
      </div>
    )
  } else {
    content = (
      <EditorPanel
        state={state}
        draft={draft}
        baseDraft={baseDraft as EditorDraft}
        errors={errors}
        busy={busy}
        onDraftChange={handleDraftChange}
        onSave={() => { void runSave(false) }}
        onSetCurrent={() => { void runSave(true) }}
        onDelete={() => { if (draft.originalSlug) setDeleteSlug(draft.originalSlug) }}
      />
    )
  }

  return (
    <div className="app-shell">
      {state ? (
        <div className="workspace">
          <Sidebar
            models={state.models}
            activeModel={state.activeModel}
            selectedSlug={selection?.kind === 'model' ? selection.slug : null}
            isNew={selection?.kind === 'new'}
            canOpenConfig={bridge.isDesktop && state.configExists}
            busy={busy}
            onSelectModel={slug => requestSelection({ kind: 'model', slug })}
            onNew={() => requestSelection({ kind: 'new' })}
            onOpenConfig={() => { void openConfig() }}
            onOpenSettings={() => setSettingsOpen(true)}
            onRefresh={requestReload}
          />
          <main className="main">
            <div className="main-inner">{content}</div>
          </main>
        </div>
      ) : (
        <main className="main main-solo">
          <div className="main-inner">{content}</div>
        </main>
      )}

      {leaveConfirm ? (
        <ConfirmDialog
          title="放弃未保存的更改？"
          confirmLabel="放弃"
          cancelLabel="继续编辑"
          tone="danger"
          onCancel={() => setLeaveConfirm(null)}
          onConfirm={() => leaveConfirm.run()}
        />
      ) : null}

      {deleteSlug ? (
        <ConfirmDialog
          title="删除模型？"
          description={deleteTarget ? `「${deleteTarget.displayName}」将从模型列表中删除。` : undefined}
          confirmLabel="删除"
          cancelLabel="取消"
          tone="danger"
          busy={busy}
          onCancel={() => setDeleteSlug(null)}
          onConfirm={() => { void confirmDelete() }}
        />
      ) : null}

      {settingsOpen ? (
        <SettingsDialog
          accent={accent}
          cornerStyle={cornerStyle}
          autoActivate={autoActivate}
          codexHome={state?.codexHome ?? ''}
          onAccentChange={changeAccent}
          onCornerStyleChange={changeCornerStyle}
          onAutoActivateChange={changeAutoActivate}
          onOpenConfigFolder={() => { void openConfigFolder() }}
          onClose={() => setSettingsOpen(false)}
        />
      ) : null}

      {toast ? (
        <div
          className={`toast${toast.tone === 'error' ? ' is-error' : ''}`}
          role={toast.tone === 'error' ? 'alert' : 'status'}
          aria-live="polite"
        >
          {toast.message}
        </div>
      ) : null}
    </div>
  )
}
