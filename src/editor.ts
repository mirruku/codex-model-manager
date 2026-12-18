import { sortEfforts } from './core/efforts.ts'
import type {
  AuthMode,
  ManagerState,
  ModelInfo,
  ProviderInfo,
  SaveModelInput,
} from './core/types.ts'

export const NEW_PROVIDER = '__new__'

export interface ProviderDraft {
  providerId: string
  name: string
  baseUrl: string
  authMode: AuthMode
  envKey: string
  apiKey: string
  clearToken: boolean
}

export interface EditorDraft {
  originalSlug: string | null
  slug: string
  displayName: string
  reasoning: boolean
  efforts: string[]
  defaultEffort: string
  contextRaw: string
  imageInput: boolean
  provider: ProviderDraft
}

export type EditorField =
  | 'slug'
  | 'context'
  | 'efforts'
  | 'defaultEffort'
  | 'baseUrl'
  | 'envKey'
  | 'apiKey'

export type EditorErrors = Partial<Record<EditorField, string>>

export function formatTokenCount(value: number): string {
  return value > 0 ? value.toLocaleString('en-US') : ''
}

export function parseTokenCount(text: string): number | null {
  const cleaned = text.trim().replace(/[,_\s]/g, '')
  if (!/^\d+$/.test(cleaned)) return null
  const value = Number(cleaned)
  return Number.isSafeInteger(value) && value > 0 ? value : null
}

export function seedReasoning(choices: readonly string[]): { efforts: string[]; defaultEffort: string } {
  const sorted = sortEfforts(choices)
  let efforts = ['low', 'medium', 'high'].filter(effort => sorted.includes(effort))
  if (efforts.length === 0) efforts = sorted.slice(0, Math.min(3, Math.max(1, sorted.length)))
  if (efforts.length === 0) efforts = ['low']
  const defaultEffort = efforts.includes('medium')
    ? 'medium'
    : efforts.includes('high')
      ? 'high'
      : (efforts[efforts.length - 1] as string)
  return { efforts, defaultEffort }
}

function providerDraftFromInfo(providerId: string, provider: ProviderInfo | undefined): ProviderDraft {
  if (!provider) {
    return {
      providerId,
      name: providerId,
      baseUrl: '',
      authMode: 'apiKey',
      envKey: '',
      apiKey: '',
      clearToken: false,
    }
  }
  return {
    providerId,
    name: provider.name,
    baseUrl: provider.baseUrl,
    authMode: provider.authMode === 'env' ? 'env' : 'apiKey',
    envKey: provider.envKey ?? '',
    apiKey: '',
    clearToken: false,
  }
}

function emptyNewProvider(): ProviderDraft {
  return {
    providerId: NEW_PROVIDER,
    name: '',
    baseUrl: '',
    authMode: 'apiKey',
    envKey: '',
    apiKey: '',
    clearToken: false,
  }
}

function defaultNewProvider(state: ManagerState): ProviderInfo | undefined {
  const active = state.providers.find(provider => provider.id === state.activeProvider && !provider.builtin)
  if (active) return active
  return state.providers.find(provider => !provider.builtin)
}

export function draftFromModel(state: ManagerState, model: ModelInfo): EditorDraft {
  const provider = state.providers.find(candidate => candidate.id === model.providerId)
  return {
    originalSlug: model.slug,
    slug: model.slug,
    displayName: model.displayName,
    reasoning: model.reasoning,
    efforts: [...model.efforts],
    defaultEffort: model.defaultEffort,
    contextRaw: formatTokenCount(model.contextWindow),
    imageInput: model.imageInput,
    provider: providerDraftFromInfo(model.providerId, provider),
  }
}

export function newDraft(state: ManagerState): EditorDraft {
  const provider = defaultNewProvider(state)
  const seed = seedReasoning(state.effortChoices)
  return {
    originalSlug: null,
    slug: '',
    displayName: '',
    reasoning: true,
    efforts: seed.efforts,
    defaultEffort: seed.defaultEffort,
    contextRaw: '',
    imageInput: false,
    provider: provider ? providerDraftFromInfo(provider.id, provider) : emptyNewProvider(),
  }
}

export function defaultSelectionSlug(state: ManagerState): string | null {
  if (state.models.some(model => model.slug === state.activeModel)) return state.activeModel
  return state.models[0]?.slug ?? null
}

export function effortChoicesForDraft(state: ManagerState, draft: EditorDraft): string[] {
  return sortEfforts([...state.effortChoices, ...draft.efforts])
}

function comparableDraft(draft: EditorDraft): string {
  return JSON.stringify({
    originalSlug: draft.originalSlug,
    slug: draft.slug.trim(),
    displayName: draft.displayName.trim(),
    reasoning: draft.reasoning,
    efforts: sortEfforts(draft.efforts),
    defaultEffort: draft.defaultEffort,
    context: parseTokenCount(draft.contextRaw) ?? `raw:${draft.contextRaw.trim()}`,
    imageInput: draft.imageInput,
    provider: {
      providerId: draft.provider.providerId,
      name: draft.provider.name.trim(),
      baseUrl: draft.provider.baseUrl.trim(),
      authMode: draft.provider.authMode,
      envKey: draft.provider.envKey.trim(),
      apiKey: draft.provider.apiKey.trim(),
      clearToken: draft.provider.clearToken,
    },
  })
}

export function sameDraft(left: EditorDraft, right: EditorDraft): boolean {
  return comparableDraft(left) === comparableDraft(right)
}

export function selectedProviderInfo(state: ManagerState, draft: EditorDraft): ProviderInfo | undefined {
  if (draft.provider.providerId === NEW_PROVIDER) return undefined
  return state.providers.find(provider => provider.id === draft.provider.providerId)
}

export function validateDraft(draft: EditorDraft, state: ManagerState): EditorErrors {
  const errors: EditorErrors = {}
  const slug = draft.slug.trim()
  if (!slug) {
    errors.slug = '请输入模型名'
  } else if (/[\r\n\t]/.test(slug)) {
    errors.slug = '模型名不能包含换行或制表符'
  } else if (state.models.some(model => model.slug === slug && model.slug !== draft.originalSlug)) {
    errors.slug = '已存在同名模型'
  }

  if (parseTokenCount(draft.contextRaw) === null) {
    errors.context = '请输入正整数上下文大小'
  }

  if (draft.reasoning) {
    if (draft.efforts.length === 0) errors.efforts = '请至少选择一个推理强度'
    else if (!draft.efforts.includes(draft.defaultEffort)) errors.defaultEffort = '默认强度必须在可用强度中'
  }

  const provider = selectedProviderInfo(state, draft)
  if (!provider?.builtin) {
    const baseUrl = draft.provider.baseUrl.trim()
    if (!baseUrl) {
      errors.baseUrl = '请填写 Base URL'
    } else {
      try {
        const parsed = new URL(baseUrl)
        if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
          errors.baseUrl = 'Base URL 需要以 http:// 或 https:// 开头'
        }
      } catch {
        errors.baseUrl = 'Base URL 格式不正确'
      }
    }

    if (draft.provider.authMode === 'env') {
      const envKey = draft.provider.envKey.trim()
      if (!envKey) errors.envKey = '请填写环境变量名'
      else if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(envKey)) errors.envKey = '环境变量名格式不正确'
    } else {
      const apiKey = draft.provider.apiKey.trim()
      if (/[\s\u0000-\u001F\u007F]/.test(apiKey)) errors.apiKey = 'API Key 不能包含空白或控制字符'
    }
  }
  return errors
}

export function buildSaveInput(draft: EditorDraft, activate: boolean): SaveModelInput {
  const isNewProvider = draft.provider.providerId === NEW_PROVIDER
  return {
    originalSlug: draft.originalSlug,
    slug: draft.slug.trim(),
    displayName: draft.displayName.trim(),
    reasoning: draft.reasoning,
    efforts: draft.reasoning ? sortEfforts(draft.efforts) : [],
    defaultEffort: draft.reasoning ? draft.defaultEffort : '',
    contextWindow: parseTokenCount(draft.contextRaw) ?? 0,
    imageInput: draft.imageInput,
    provider: {
      id: isNewProvider ? '' : draft.provider.providerId,
      isNew: isNewProvider,
      name: draft.provider.name.trim(),
      baseUrl: draft.provider.baseUrl.trim(),
      authMode: draft.provider.authMode,
      envKey: draft.provider.envKey.trim(),
      apiKey: draft.provider.apiKey.trim(),
      clearToken: draft.provider.clearToken,
    },
    activate,
  }
}

export function draftTitle(draft: EditorDraft, isNew: boolean): string {
  const displayName = draft.displayName.trim()
  const slug = draft.slug.trim()
  if (displayName) return displayName
  if (slug) return slug
  return isNew ? '新模型' : '模型'
}
