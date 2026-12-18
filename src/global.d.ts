export {}

declare global {
  interface WebView2MessageEvent {
    data: unknown
  }

  interface WebView2 {
    postMessage(message: unknown): void
    addEventListener(type: 'message', listener: (event: WebView2MessageEvent) => void): void
  }

  interface Window {
    chrome?: {
      webview?: WebView2
    }
  }
}
