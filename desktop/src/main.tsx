import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { App } from '@/App'
import '@/index.css'

if (typeof window !== 'undefined') {
  const h = window.location.hash || ''
  if (h.startsWith('#/overlay') || h.startsWith('#/music-card') || h.startsWith('#/music-lyrics')) {
    document.documentElement.classList.add('echo-transparent')
  }
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
