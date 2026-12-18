import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App.tsx'
import './styles.css'
import { applyCornerStyle, loadCornerStyle } from './preferences.ts'
import { applyAccent, loadAccent } from './theme.ts'

applyAccent(loadAccent())
applyCornerStyle(loadCornerStyle())

createRoot(document.getElementById('root') as HTMLElement).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
