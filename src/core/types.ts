export type AuthMode = 'apiKey' | 'env'

export const EFFORT_SEQUENCE = [
  'minimal',
  'low',
  'medium',
  'high',
  'xhigh',
  'max',
  'ultra',
  'persistent',
] as const

export interface ModelInfo {
  slug: string
  displayName: string
  reasoning: boolean
  efforts: string[]
  defaultEffort: string
  contextWindow: number
  imageInput: boolean
  providerId: string
}

export interface ProviderInfo {
  id: string
  name: string
  baseUrl: string
  wireApi: string
  authMode: AuthMode | 'builtin'
  envKey: string | null
  hasToken: boolean
  tokenMasked: string | null
  builtin: boolean
  gateway: boolean
}

export interface GatewayState {
  enabled: boolean
  port: number
  running: boolean
  autoStart: boolean
  timeoutSeconds: number
  baseUrl: string
  error: string | null
}

export interface GatewayInput {
  enabled: boolean
  port: number
  autoStart: boolean
  timeoutSeconds: number
}

export interface ManagerState {
  codexHome: string
  configPath: string
  catalogPath: string
  catalogConfigured: boolean
  configExists: boolean
  catalogExists: boolean
  models: ModelInfo[]
  providers: ProviderInfo[]
  activeModel: string
  activeProvider: string
  activeModelProvider: string
  activeEffort: string
  effortChoices: string[]
  gateway: GatewayState
}

export interface ProviderInput {
  id: string
  isNew: boolean
  name: string
  baseUrl: string
  authMode: AuthMode
  envKey: string
  apiKey: string
  clearToken: boolean
}

export interface SaveModelInput {
  originalSlug: string | null
  slug: string
  displayName: string
  reasoning: boolean
  efforts: string[]
  defaultEffort: string
  contextWindow: number
  imageInput: boolean
  provider: ProviderInput
  activate: boolean
}

export type ApiResult<T> =
  | { ok: true; value: T }
  | { ok: false; error: string }

export interface CodexApi {
  getState(): Promise<ApiResult<ManagerState>>
  saveModel(input: SaveModelInput): Promise<ApiResult<ManagerState>>
  activateModel(slug: string): Promise<ApiResult<ManagerState>>
  repairActiveProvider(): Promise<ApiResult<ManagerState>>
  applyGateway(input: GatewayInput): Promise<ApiResult<ManagerState>>
  deleteModel(slug: string): Promise<ApiResult<ManagerState>>
  openConfig(): Promise<ApiResult<null>>
  openConfigFolder(): Promise<ApiResult<null>>
}

export interface CodexBridge extends CodexApi {
  isDesktop: boolean
}
