import type {
  ApiResult,
  CodexBridge,
  GatewayInput,
  ManagerState,
  SaveModelInput,
} from './core/types.ts'

type Pending = (result: unknown) => void

function unavailable<T>(): Promise<ApiResult<T>> {
  return Promise.resolve({ ok: false, error: '请在 Codex 模型管理桌面应用中打开' })
}

function createWebViewBridge(webview: WebView2): CodexBridge {
  let sequence = 0
  const pending = new Map<number, Pending>()

  webview.addEventListener('message', event => {
    let payload: unknown = event.data
    if (typeof payload === 'string') {
      try {
        payload = JSON.parse(payload)
      } catch {
        return
      }
    }
    if (typeof payload !== 'object' || payload === null) return
    const record = payload as { id?: number; result?: unknown }
    if (typeof record.id !== 'number' || !('result' in record)) return
    const resolve = pending.get(record.id)
    if (!resolve) return
    pending.delete(record.id)
    resolve(record.result)
  })

  const call = <T>(method: string, params?: unknown): Promise<ApiResult<T>> => {
    return new Promise(resolve => {
      const id = ++sequence
      pending.set(id, result => resolve(result as ApiResult<T>))
      webview.postMessage({ id, method, params })
    })
  }

  return {
    isDesktop: true,
    getState: () => call<ManagerState>('getState'),
    saveModel: (input: SaveModelInput) => call<ManagerState>('saveModel', input),
    activateModel: (slug: string) => call<ManagerState>('activateModel', { slug }),
    repairActiveProvider: () => call<ManagerState>('repairActiveProvider'),
    applyGateway: (input: GatewayInput) => call<ManagerState>('applyGateway', input),
    deleteModel: (slug: string) => call<ManagerState>('deleteModel', { slug }),
    openConfig: () => call<null>('openConfig'),
    openConfigFolder: () => call<null>('openConfigFolder'),
  }
}

const webview = window.chrome?.webview

const browserBridge: CodexBridge = {
  isDesktop: false,
  getState: () => unavailable(),
  saveModel: () => unavailable(),
  activateModel: () => unavailable(),
  repairActiveProvider: () => unavailable(),
  applyGateway: () => unavailable(),
  deleteModel: () => unavailable(),
  openConfig: () => unavailable(),
  openConfigFolder: () => unavailable(),
}

export const bridge: CodexBridge = webview ? createWebViewBridge(webview) : browserBridge
